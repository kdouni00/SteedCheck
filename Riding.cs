using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
namespace SteedBuilder {
internal sealed partial class Compatibility {
    // Canonical record stream of the unmodified game graph. No Find Steed
    // extension records or other packages participate in this value.
    internal const string GameLayout="7EBB24EE697590440F1C06F7726D22CEBCD08F176FB8F7E03166D1600FDB709B";
    Node cleanMain,cleanIdle;
    int hideIndex=-1;
    readonly List<Tuple<string,int,int>> idleChanges=new List<Tuple<string,int,int>>();
    static int Start(string page){return page=="CodePage"?250:322;}
    static void Layout(bool ok){
        Require(ok,"坐骑蓝图含不支持的结构或无效引用，无法合并。","Unsupported riding graph layout or invalid reference.");
    }
    static void Fields(Node n,params string[] expected){
        Layout(n.Fields.Count==expected.Length && expected.All(k=>n.Get(k)!=null));
    }
    static void Empty(Node n){Layout(n.Fields.Count==0 && n.Kids.Count==0);}
    static void Reference(Node n,string name){
        Fields(n,name);Layout(n.Kids.Count==0 && n[name].Type==2 && n[name].Value.Length==2);
    }
    static bool PrivateName(string name){
        return name.StartsWith("RideProbe_",StringComparison.Ordinal) ||
            name.StartsWith("RP_",StringComparison.Ordinal) || name.StartsWith("GL_",StringComparison.Ordinal);
    }
    void ValidateSymbols(){
        var names=new HashSet<string>(StringComparer.Ordinal);
        var ids=new HashSet<Guid>();
        for(int g=0;g<2;g++)for(int i=0;i<from[g].Length;i++){
            var n=from[g][i];
            CheckSymbol(n,names,ids);
            if(i<Cuts[g])continue;
            Layout(n["Index"].Num==At(g,i) && n.Kids.Count==1 && n.Kids[0].Name=="Value");
            var value=n.Kids[0];Layout(value.Kids.Count==0);
            string type=value["Type"].Text;
            int code=n["Type"].Value[0];
            if(g==0){
                Fields(n,"Name","Index","Type","ID");
                Layout(code==3 && PrivateName(n["Name"].Text) && new Guid(n["ID"].Value)!=Guid.Empty);
                if(n["Name"].Text=="RideProbe_HideIdle"){
                    Layout(type=="AnimationSimpleName");hideIndex=i;
                }
            }else if(code==5){
                Fields(n,"Index","Type","ID");Fields(value,"Type");Layout(type=="LocalPose");
                continue;
            }else{
                Fields(n,"Index","Type");Layout(code==0);
            }
            Fields(value,"Type","Value");
            var f=value["Value"];
            if(type=="AnimationSimpleName"){
                Guid id;Layout(Guid.TryParse(f.Text,out id));continue;
            }
            int width=type=="Float"?1:type=="Vector3"?3:type=="Rotator3"?4:0;
            Layout(width>0 && f.Value.Length==4*width && f.Type==(width==1?6:width==3?12:13));
            for(int v=0;v<width;v++){
                float x=BitConverter.ToSingle(f.Value,4*v);
                Layout(!float.IsInfinity(x) && !float.IsNaN(x));
            }
        }
        Layout(from[0].Length>Variables && from[0][Variables]["Name"].Text=="RideProbe_Weight" &&
            from[0][Variables].Kids[0]["Type"].Text=="Float");
    }
    void StripSharedChanges(){
        cleanMain=from[3][0].Copy();
        var listed=cleanMain.Group("Slots").ToArray();
        Layout(listed.Length==Slots+1 && listed.Last()["Slots"].Text=="RP_Mount");
        Fields(listed.Last(),"Slots");Layout(listed.Last().Kids.Count==0);
        cleanMain.Kids.Remove(listed.Last());
        cleanMain.Group("OutputVariables").Single()["Object"].Num=BaseOutput;
        foreach(string page in Pages){
            var f=Page(cleanMain,page);int cut=Start(page);
            Layout(f.Value.Length>=cut+4);
            f.Value=Bin.Part(f.Value,0,cut+2);Bin.SetH(f.Value,cut,0);
        }
        cleanIdle=from[3][Idle].Copy();
        if(hideIndex>=0)foreach(string page in Pages){
            int hits=0,stream=0;
            foreach(var f in cleanIdle.All().Where(x=>x.Name==page)){
                byte[] b=f.Value;
                for(int k=4;k+1<b.Length;k+=2){
                    if(Bin.H(b,k-4)!=22 || Bin.H(b,k-2)!=269 || Bin.H(b,k)!=hideIndex)continue;
                    Bin.SetH(b,k,BaseIdle);idleChanges.Add(Tuple.Create(page,stream,k));hits++;
                }
                stream++;
            }
            Layout(hits==1);
        }
        var core=new Node{Name=src.Name,Key=src.Key,Fields=src.Fields};
        int[] counts=new int[Sections.Length];
        foreach(var row in src.Kids){
            int g=Array.IndexOf(Sections,row.Name);
            if(g<0){core.Kids.Add(row);continue;}
            int i=counts[g]++;
            if(i>=Cuts[g])continue;
            core.Kids.Add(g==3 && i==0?cleanMain:g==3 && i==Idle?cleanIdle:row);
        }
        Require(NativeLayout.Signature(core)==GameLayout,
            "坐骑蓝图的游戏基础部分存在其他改动。请使用未合并的主包。",
            "Unexpected edits in the game portion of the riding graph. Use a clean Find Steed package.");
    }
    // Socket types are resolved through the actual variable index. A valid
    // in-range ID alone does not establish that it can carry the required pose.
    string Kind(int id){
        if(id==-1)return "-";
        int g=id<0?1:0,at=id<0?id+32768:id;
        Layout(at>=0 && at<from[g].Length);
        return from[g][at].Group("Value").Single()["Type"].Text;
    }
    void CheckNode(Node n,int inputs,int outputs,bool slot){
        string[] expects;
        Layout(n["Type"].Type==22);
        if(n.Get("Slot")!=null)Layout(n["Slot"].Text==(slot?"RP_Mount":""));

        string kind=n["Type"].Text;
        int extra=0;
        switch(kind){
            case "GrannyNode_TransformBone":
                Fields(n,"ID","Type","Slot","Bone");Layout(inputs==5 && outputs==1 && n["Bone"].Text.Length>0);
                foreach(string key in new[]{"TranslateSettings","RotationSettings","ScaleSettings"}){
                    var options=n.Group(key).Single();Fields(options,"Space","Mode");Layout(options.Kids.Count==0 && options.Fields.All(f=>f.Type==1 && f.Value.Length==1));
                }
                extra=3;expects=new[]{"Vector3","Rotator3","Vector3","LocalPose","Float","LocalPose"};break;
            case "GrannyNode_GrannyGetAnimationBoneComponentTransform":
                Fields(n,"ID","Type","Slot","Bone");Layout(inputs==1 && outputs==4 && n["Bone"].Text.Length>0);
                expects=new[]{"LocalPose","LocalPose","Vector3","Rotator3","Vector3"};break;
            case "GrannyNode_PlayAnimationFromActiveSet":
                Fields(n,"ID","Type","Duration","CurrentTime","TimeRemaining","BlendTime");
                Layout(inputs==7 && outputs==1 && n["Duration"].Num==-1 && n["CurrentTime"].Num==-1 && n["TimeRemaining"].Num==-1);
                Layout(n["BlendTime"].Type==6 && n["BlendTime"].Value.Length==4);
                float blend=BitConverter.ToSingle(n["BlendTime"].Value,0);
                Layout(!float.IsNaN(blend) && !float.IsInfinity(blend));
                expects=new[]{"AnimationSimpleName","Bool","Float","Float","Bool","Bool","Bool","LocalPose"};break;
            case "GrannyNode_Blend":Fields(n,"ID","Type","Curve");Layout(inputs==3 && outputs==1 && n["Curve"].Type==23 && n["Curve"].Text.Length<=1024);expects=new[]{"Float","LocalPose","LocalPose","LocalPose"};break;
            case "GrannyNode_GetSlotAnimationPose":Fields(n,"ID","Type","MainSequence");Layout(inputs==0 && outputs==1 && n["MainSequence"].Num==0 && slot);expects=new[]{"LocalPose"};break;
            case "GenomeAnimationNode_GetRestPose":Fields(n,"ID","Type");Layout(inputs==0 && outputs==1);expects=new[]{"LocalPose"};break;
            case "GrannyNode_LocalToTransformedLocal":Fields(n,"ID","Type");Layout(inputs==1 && outputs==1);expects=new[]{"LocalPose","LocalPose"};break;
            default:Layout(false);return;
        }
        Layout(n.Kids.Count==2*(inputs+outputs)+extra);
        var args=n.Args();
        Layout(args.Count==expects.Length);
        for(int j=0;j<args.Count;j++){
            int id=args[j];
            if(id==-1 && outputs==4 && j>=2)continue;
            Layout(Kind(id)==expects[j]);
            if(j>=inputs){
                bool passthrough=outputs==4 && j==inputs && id==args[0] && id==BaseOutput;
                Layout(passthrough || (id<0?id+32768>=Stack:id>=Variables));
            }
        }
    }
    // The two executable variants must call the same nodes in the same order.
    // A call contains packed input/output counts, socket ranges, then objects.
    List<int> CheckCalls(Node seq,string page,int start,HashSet<int> seen){
        var callIds=new List<int>();var data=Page(seq,page);
        byte[] b=data.Value;int i=start;
        Layout(data.Type==25 && b.Length%2==0 && b.Length>=i+2);
        var writes=new HashSet<int>();
        while(i+2<=b.Length && Bin.H(b,i)!=0){
            int op=Bin.H(b,i);
            if(op==23 && page=="CodePageDebug"){Layout(i+20<=b.Length);i+=18;continue;}
            Layout(op==2 && i+8<=b.Length);
            int id=Bin.H(b,i+2);Layout(id>=Nodes && id<from[2].Length && seen.Add(id));
            var node=from[2][id];Layout(node["ID"].Num==id);
            var args=node.Group("InputSockets").Concat(node.Group("OutputSockets")).ToArray();
            var info=node.Group("InputSocketInfo").Concat(node.Group("OutputSocketInfo")).ToArray();
            int inputs=node.Group("InputSockets").Count(),outputs=args.Length-inputs;
            CheckNode(node,inputs,outputs,start==0);
            int counts=inputs+outputs*256;
            Layout(Bin.H(b,i+4)==counts && Bin.H(b,i+6)==counts && info.Length==args.Length && i+8+args.Length*6<=b.Length);
            i+=8;
            for(int j=0;j<args.Length;j++){
                var f=info[j];Fields(f,"Index","Count");Layout(f.Kids.Count==0);
                foreach(string label in new[]{"Index","Count"}){
                    var val=f[label];Layout(val.Type==4 && val.Value.Length==4 && Bin.I(val.Value,0)==Bin.H(b,i));
                    i+=2;
                }
                Layout(Bin.I(f["Index"].Value,0)==(j<inputs?j:j-inputs) && Bin.I(f["Count"].Value,0)==1);
            }
            var actual=node.Args();Layout(actual.Count==args.Length);
            for(int j=0;j<args.Length;j++){
                Reference(args[j],"Object");
                int x=args[j]["Object"].Num;
                Layout(x==Bin.H(b,i) && x==actual[j] && (x<0?x==-1 || x+32768<from[1].Length:x<from[0].Length));
                if(j>=inputs && x!=-1)writes.Add(x);
                i+=2;
            }
            callIds.Add(id);
        }
        int output=seq.Group("OutputVariables").Single()["Object"].Num;
        Layout(i+2==b.Length && callIds.Count>0 && output< -1 && output+32768>=Stack && writes.Contains(output) && Kind(output)=="LocalPose");
        return callIds;
    }
    void ValidateRiding(){
        Layout(src["BuildID"].Type==31 && src["BuildID"].Value.Length==16 &&
            from[3].Length==Sequences+1 && from[4].Length==Slots+1);
        ValidateSymbols();
        StripSharedChanges();
        var slot=from[4].Last();Fields(slot,"Sequence","Name");
        Layout(slot.Kids.Count==0 && slot["Sequence"].Num==Sequences && slot["Name"].Text=="RP_Mount");
        var seq=from[3].Last();Fields(seq,"Type","Index","OutFlowIndex");
        Layout(seq["Index"].Num==Sequences && seq["Type"].Text=="AnimationGraph" && seq["OutFlowIndex"].Num==-1);
        Layout(seq.Kids.Count==5);
        Reference(seq.Group("OutputVariables").Single(),"Object");
        Empty(seq.Group("EventMap").Single());Empty(seq.Group("CallEventMap").Single());
        var path=seq.Group("CallPath").Single();Layout(path.Fields.Count==0 && path.Kids.Count==1);
        var branch=path.Group("Branches").Single();
        Fields(branch,"CodePage","FunctionPatchTable","CodePageDebug","FunctionPatchTableDebug");
        Layout(branch.Kids.Count==0 && branch["FunctionPatchTable"].Type==25 && branch["FunctionPatchTableDebug"].Type==25 &&
            branch["FunctionPatchTable"].Value.Length==0 && branch["FunctionPatchTableDebug"].Value.Length==0);
        var binding=seq.Group("Slots").Single();Fields(binding,"Slots");
        Layout(binding["Slots"].Text=="RP_Mount" && binding.Kids.Count==0);
        var normal=new HashSet<int>();var debug=new HashSet<int>();
        foreach(var part in new[]{from[3][0],seq}){
            var a=CheckCalls(part,Pages[0],part==seq?0:Start(Pages[0]),normal);
            var b=CheckCalls(part,Pages[1],part==seq?0:Start(Pages[1]),debug);
            Layout(a.SequenceEqual(b));
        }
        Layout(normal.Count==from[2].Length-Nodes);
    }
}
}
