using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace SteedBuilder {
// Layout of the stock game sections in the supported Find Steed character graph.
// Every destination index comes from the local graph. No other package identity
// is needed to decide whether the riding extension can be appended.
internal sealed partial class Compatibility {
    const int Variables=1794, Stack=7793, Nodes=2448, Sequences=710, Slots=7;
    const int Idle=675, BaseOutput=-29379, BaseIdle=-28582;
    static readonly string[] Sections={"Variables","StackVariables","Nodes","Sequences","Slots"};
    static readonly int[] Cuts={Variables,Stack,Nodes,Sequences,Slots};
    static readonly string[] Pages={"CodePage","CodePageDebug"};
    readonly Graph graph;
    readonly Node src,dst;
    readonly Node[][] from=new Node[5][],into=new Node[5][];
    readonly int[] shift=new int[5];
    readonly HashSet<int> native=new HashSet<int>();
    readonly List<Action<Node>> undoIdle=new List<Action<Node>>();
    static void Require(bool ok,string cn,string en){
        if(!ok)throw new InvalidDataException(AppCore.T(cn,en));
    }
    static bool EqualField(Node a,Node b,string name){
        var x=a.Get(name);var y=b.Get(name);
        return x==null?y==null:x.Same(y);
    }
    static Field Page(Node n,string which){
        return n.All().First(a=>a.Name==which);
    }
    static string IndexKey(int group){
        return group==2?"ID":group==4?"Sequence":"Index";
    }
    static int At(int group,int index){
        return group==1?index-32768:index;
    }
    internal static int Priority(int other){
        Require(other>=0 && other<=byte.MaxValue,"包优先级无效。","Invalid package priority.");
        return other==byte.MaxValue ? byte.MaxValue : Math.Max(34,other+1);
    }
    Compatibility(byte[] own,byte[] other){
        src=new Graph(own).Root;
        graph=new Graph(other);dst=graph.Root;
        Require(src["Version64"].Same(dst.Get("Version64")) && src["CompatibleVisual"].Same(dst.Get("CompatibleVisual")),
            "蓝图版本或适用骨架不同。","Different graph version or skeleton.");
        Bin.Need(dst["BuildID"].Type==31 && dst["BuildID"].Value.Length==16);
        for(int g=0;g<Sections.Length;g++){
            from[g]=src.Group(Sections[g]).ToArray();
            into[g]=dst.Group(Sections[g]).ToArray();
            int n=into[g].Length;
            Bin.Need(from[g].Length>=Cuts[g] && from[g].Length<=(g==1?32767:32768));
            Require(n>=Cuts[g],"缺少原版记录："+Sections[g],"Missing base entries in "+Sections[g]);
            shift[g]=n-Cuts[g];
            Require(n+from[g].Length-Cuts[g] <= (g==1?32767:32768),
                "合并后索引超出范围："+Sections[g],"Index limit exceeded in "+Sections[g]);
        }
        ValidateRiding();
        CheckLayout();
    }
    void CheckLayout(){
        var names=new HashSet<string>(StringComparer.Ordinal);
        var ids=new HashSet<Guid>();
        for(int g=0;g<4;g++){
            for(int i=0;i<into[g].Length;i++){
                Node n=into[g][i];
                Require(n[IndexKey(g)].Num==At(g,i),"索引不连续："+Sections[g],"Broken index order in "+Sections[g]);
                if(i<Cuts[g]){
                    var b=from[g][i];
                    Require(EqualField(n,b,"Type") && (g>=2 || (EqualField(n,b,"Name") && EqualField(n,b,"ID"))),
                        "原版记录已改序或类型不同："+Sections[g]+" "+i,
                        "Base identity or type mismatch in "+Sections[g]+" "+i);
                }
                if(g<2)CheckSymbol(n,names,ids);
            }
            if(g<2)foreach(var n in from[g].Skip(Cuts[g]))CheckSymbol(n,names,ids);
        }
        // A slot is both a row in the global table and an entry in the main
        // sequence. Both views must refer to the same named animation graph.
        var slots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var listed=into[3][0].Group("Slots").ToArray();
        Require(listed.Length==into[4].Length,"主序列与槽位表不一致。","Slot count differs from the main sequence.");
        for(int i=0;i<into[4].Length;i++){
            string name=into[4][i]["Name"].Text;
            int index=into[4][i]["Sequence"].Num;
            Require(!String.Equals(name,"RP_Mount",StringComparison.OrdinalIgnoreCase) && slots.Add(name),
                "骑乘槽位已存在或槽位重名。","Reserved or duplicate animation slot.");
            Require(index>=0 && index<into[3].Length && into[3][index]["Type"].Text=="AnimationGraph" &&
                listed[i]["Slots"].Text==name && (i>=Slots || from[4][i].Same(into[4][i])),
                "槽位映射冲突，序号 "+i+"。","Incompatible slot mapping at "+i+".");
        }
        // Validate every exposed reference. Private functions not touched by
        // the riding extension retain their own opaque instruction streams.
        int normal=0,debug=0;
        foreach(var f in dst.All()){
            if(f.Name=="Object" && f.Type!=2){
                Bin.Need((f.Type==22 && f.Text.Length<=1024) || (f.Type==6 && f.Value.Length==4));
            }else if(f.Name=="Object"){
                int id=f.Num;
                Require(id==-1 || (id>=0?id<into[0].Length:id+32768<into[1].Length),
                    "蓝图含无效变量引用。","Variable reference out of range.");
            }else if(f.Name=="MainSequence" || f.Name=="StateMachine"){
                Require(f.Num>=0 && f.Num<into[3].Length,"蓝图含无效序列引用。","Sequence reference out of range.");
            }else if(f.Name==Pages[0] || f.Name==Pages[1]){
                byte[] p=f.Value;
                Require(f.Type==25 && p.Length>=2 && p.Length%2==0 && Bin.H(p,p.Length-2)==0,
                    "指令流缺少有效结尾。","Invalid instruction stream terminator.");
                if(f.Name==Pages[0])normal++;else debug++;
            }
        }
        Require(normal==debug,"正常指令与调试指令数量不一致。","Mismatched normal and debug streams.");
        for(int i=0;i<into[3].Length;i++){
            int pending=0;
            foreach(var a in into[3][i].All()){
                if(a.Name==Pages[0])pending++;
                if(a.Name==Pages[1])pending--;
                Bin.Need(pending==0 || pending==1);
            }
            Bin.Need(pending==0);
        }
        foreach(var n in from[2].Skip(Nodes).Concat(from[3].Skip(Sequences)))
            foreach(var arg in n.Args())Map(arg);
        if(hideIndex>=0)Map(BaseIdle);
        Map(BaseOutput);
    }
    static void CheckSymbol(Node n,HashSet<string> names,HashSet<Guid> ids){
        var type=n["Type"];Bin.Need(type.Type==1 && type.Value.Length==1);
        var name=n.Get("Name");var id=n.Get("ID");
        if(name!=null){
            Bin.Need(name.Value.Length<=4096);
            string symbol=name.Text;
            if(symbol.Length!=0)Require(names.Add(symbol),"变量重名。","Duplicate variable.");
        }
        if(id!=null){
            Bin.Need(id.Type==31 && id.Value.Length==16);
            Require(ids.Add(new Guid(id.Value)),"存在重复的变量标识。","Variable ID collision.");
        }
    }
    int Map(int id){
        if(id==-1)return id;
        int group=id<0?1:0,idx=group==1?id+32768:id;
        Bin.Need(idx>=0 && idx<from[group].Length);
        if(idx>=Cuts[group])return checked((short)(id+shift[group]));
        if(native.Add(id))
            Require(from[group][idx].Same(into[group][idx]),
                "骑乘依赖的原版变量已被改写："+id,"Shared base variable was edited: "+id);
        return id;
    }
    void Append(int g){
        int index=dst.Kids.FindLastIndex(n=>n.Name==Sections[g]);
        Bin.Need(index>=0);
        var additions=new List<Node>();
        for(int i=Cuts[g];i<from[g].Length;i++){
            Node n=from[g][i].Copy();
            var f=n[IndexKey(g)];
            if(g==4) {
                Bin.Need(f.Num==Sequences && n["Name"].Text=="RP_Mount");
                f.Num+=shift[3];
            }else{
                Bin.Need(f.Num==At(g,i));
                f.Num+=shift[g];
            }
            foreach(var a in n.All())if(a.Name=="Object")a.Num=Map(a.Num);
            additions.Add(n);
        }
        dst.Kids.InsertRange(index+1,additions);
    }
    static void Conflict(int seq){
        throw new InvalidDataException(AppCore.T("双方都改动了序列 "+seq+"，无法无损合并。",
            "Overlapping edits in sequence "+seq+"."));
    }
    // Compare the complete base sequence, including both bytecode streams,
    // output and original slots. Extra independent slots remain attached.
    void CheckMain(){
        var host=into[3][0].Copy();
        int keep=Slots;
        host.Kids.RemoveAll(n=>n.Name=="Slots" && --keep<0);
        if(!cleanMain.Same(host))Conflict(0);
    }
    void PatchIdle(){
        if(hideIndex<0)return;
        Node target=into[3][Idle];
        if(!cleanIdle.Same(target))Conflict(Idle);
        foreach(var change in idleChanges){
            string kind=change.Item1;int stream=change.Item2,position=change.Item3;
            var data=target.All().Where(f=>f.Name==kind).ElementAt(stream).Value;
            Bin.SetH(data,position,Map(hideIndex));
            undoIdle.Add(delegate(Node branch){
                var bytes=branch.All().Where(f=>f.Name==kind).ElementAt(stream).Value;
                Bin.Need(Bin.H(bytes,position)==Map(hideIndex));
                Bin.SetH(bytes,position,BaseIdle);
            });
        }
    }
    // Move only Find Steed's calls. Check every encoded socket against its
    // node on both sides. Existing node indices never move.
    void Relocate(byte[] p,int i,bool debug,Node[] nodes,HashSet<int> seen){
        while(Bin.H(p,i)!=0){
            int op=Bin.H(p,i);
            if(op==23 && debug){i+=18;continue;}
            Bin.Need(op==2);
            int before=Bin.H(p,i+2),after=before+shift[2];
            Bin.Need(before>=Nodes && before<from[2].Length && seen.Add(before));
            Bin.SetH(p,i+2,after);
            var args=from[2][before].Args();var dest=nodes[after].Args();
            Bin.Need(dest.Count==args.Count);
            i+=8+4*args.Count;
            for(int j=0;j<args.Count;j++){
                Bin.Need(Bin.H(p,i)==args[j] && Map(args[j])==dest[j]);
                Bin.SetH(p,i,dest[j]);i+=2;
            }
        }
        Bin.Need(i+2==p.Length);
    }
    // Undo exactly the inserted rows and the two localized edits on a newly
    // decoded output. The normalized result must reproduce the complete input,
    // including unrecognized branches, event maps and all opaque code.
    void VerifyPreservation(Graph readback,byte[] original,byte[] buildId,int[] prefix){
        var root=readback.Root;
        var extra=new HashSet<Node>();
        for(int g=0;g<Sections.Length;g++)
            foreach(var n in root.Group(Sections[g]).Skip(into[g].Length))extra.Add(n);
        root.Kids.RemoveAll(extra.Contains);
        root["BuildID"].Value=buildId;
        var seq=root.Group("Sequences").ToArray();
        var main=seq[0];var tail=main.Group("Slots").Last();
        Bin.Need(tail["Slots"].Text=="RP_Mount");
        main.Kids.Remove(tail);
        var output=main.Group("OutputVariables").Single()["Object"];
        Bin.Need(output.Num==Map(from[3][0].Group("OutputVariables").Single()["Object"].Num));
        output.Num=BaseOutput;
        for(int i=0;i<Pages.Length;i++){
            var stream=Page(main,Pages[i]);
            stream.Value=Bin.Part(stream.Value,0,prefix[i]+2);
            Bin.SetH(stream.Value,prefix[i],0);
        }
        foreach(var undo in undoIdle)undo(seq[Idle]);
        Require(original.SequenceEqual(readback.Serialize()),
            "回读检查发现额外改动，已停止合并。","Input preservation check failed. Merge cancelled.");
    }
    byte[] Build(){
        CheckMain();
        byte[] originalFile=graph.Serialize();
        byte[] oldId=dst["BuildID"].Value;
        int[] prefix=Pages.Select(p=>Page(into[3][0],p).Value.Length-2).ToArray();
        PatchIdle();
        for(int g=0;g<Sections.Length;g++)Append(g);
        Node original=from[3][0],main=into[3][0],slot=dst.Group("Sequences").Last();
        Node[] nodes=dst.Group("Nodes").ToArray();
        main.Group("OutputVariables").Single()["Object"].Num=Map(original.Group("OutputVariables").Single()["Object"].Num);
        main.Kids.Insert(main.Kids.FindLastIndex(n=>n.Name=="Slots")+1,original.Group("Slots").Last().Copy());
        foreach(var page in Pages){
            var seen=new HashSet<int>();
            var host=Page(main,page);
            byte[] bytes=(byte[])Page(original,page).Value.Clone();
            Relocate(bytes,host.Value.Length-2,page==Pages[1],nodes,seen);
            host.Value=bytes;
            var mount=Page(slot,page);
            Relocate(mount.Value,0,page==Pages[1],nodes,seen);
            Bin.Need(seen.Count==from[2].Length-Nodes);
        }
        // Give distinct outputs distinct, reproducible build identities.
        byte[] build;
        using(var sha=SHA256.Create())build=Bin.Part(sha.ComputeHash(graph.Serialize()),0,16);
        build[7]=(byte)((build[7]&15)|80);build[8]=(byte)((build[8]&63)|128);
        dst["BuildID"].Value=build;
        byte[] encoded=graph.Serialize();
        Graph readback=new Graph(encoded);
        Node result=readback.Root;
        Bin.Need(dst.Same(result));
        for(int g=0;g<Sections.Length;g++){
            var rows=result.Group(Sections[g]).ToArray();
            Bin.Need(rows.Length==into[g].Length+from[g].Length-Cuts[g]);
            for(int i=0;i<rows.Length;i++){
                if(g!=4)Bin.Need(rows[i][IndexKey(g)].Num==At(g,i));
                else Bin.Need(rows[i]["Sequence"].Num>=0 && rows[i]["Sequence"].Num<slot["Index"].Num+1);
            }
        }
        VerifyPreservation(readback,originalFile,oldId,prefix);
        return encoded;
    }
    internal static byte[] Merge(byte[] own,byte[] other) {
        try {
            return new Compatibility(own,other).Build();
        }catch(InvalidDataException){throw;}
        catch(Exception ex){
            throw new InvalidDataException(AppCore.T("蓝图结构不完整或不受支持。","Malformed or unsupported graph layout."),ex);
        }
    }
}
}
