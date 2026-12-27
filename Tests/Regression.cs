using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Drawing;
using System.Reflection;
using System.Diagnostics;
using System.Collections.Generic;

namespace SteedBuilder {
// Regression fixtures are created from a local clean game file and are never installed.
internal static partial class Regression {
    static string home,mods,main,other,profile;
    static byte[] original,pristine,stock;
    static int passed;
    static void Check(bool ok,string name){
        if(!ok)throw new Exception(name);
        passed++;Console.WriteLine("PASS "+name);
    }
    static byte[] Edit(byte[] bytes,Action<Node> change){
        var g=new Graph(bytes);
        change(g.Root);return g.Serialize();
    }
    static void Add(Node graph,string group,Node n){
        int i=graph.Kids.FindLastIndex(x=>x.Name==group);
        graph.Kids.Insert(i+1,n);
    }
    static void Variable(Node g,int index) {
        var v=g.Group("Variables").First().Copy();
        v["Index"].Num=g.Group("Variables").Count();
        v["ID"].Value=Guid.NewGuid().ToByteArray();
        v["Name"].Value=Encoding.UTF8.GetBytes("TestValue"+index+"\0");
        Add(g,"Variables",v);
    }
    static byte[] Expand(int count){
        return Edit(pristine,g=>{
            for(int i=0;i<count;++i)Variable(g,i);
            for(int i=0;i<2*count;++i) {
                var v=g.Group("StackVariables").First(x=>x.Get("Name")==null && x.Get("ID")==null).Copy();
                v["Index"].Num=g.Group("StackVariables").Count()-32768;
                Add(g,"StackVariables",v);
            }
            var n=g.Group("Nodes").First(z=>z["Type"].Text=="GrannyNode_BlendByBool").Copy();
            n["ID"].Num=g.Group("Nodes").Count();Add(g,"Nodes",n);
            var fun=g.Group("Sequences").First(z=>z["Type"].Text=="Function").Copy();
            fun["Index"].Num=g.Group("Sequences").Count();Add(g,"Sequences",fun);
        });
    }
    static Node Seq(Node g,int i){return g.Group("Sequences").ElementAt(i);}
    static void ExpectFailure(string label,byte[] test,string contains){
        string reason=null;
        try{Compatibility.Merge(stock,test);}catch(InvalidDataException ex){reason=ex.Message;}
        Check(reason!=null && reason.Contains(contains),label+" ["+reason+"]");
    }
    static void Rejected(string label,Action<Node> edit,string contains){
        ExpectFailure(label,Edit(pristine,edit),contains);
    }
    const string TestId="2a4aaac9-539c-45a7-829f-4f717e92449d";
    const string Meta="<save><region id='Config'><node id='root'><children><node id='ModuleInfo'><attribute id='Folder' value='Fixture'/><attribute id='UUID' value='"+TestId+"'/></node></children></node></region></save>";
    static void Profile(bool on) {
        string start="<save><region id='ModuleSettings'><node id='root'><children><node id='Mods'><children><node id='ModuleShortDesc'><attribute id='Folder' value='RideProbe'/><attribute id='UUID' value='8c41c42e-fa33-4827-8128-bff75e24a091'/></node>";
        if(on)start+="<node id='ModuleShortDesc'><attribute id='Folder' value='Fixture'/><attribute id='UUID' value='"+TestId+"'/></node>";
        File.WriteAllText(profile,start+"</children></node></children></node></region></save>");
    }
    static Scan Read(){return AppCore.Find(mods,profile);}
    static void MakePak(byte[] graph,int priority,int compression,string xml=Meta){
        byte[] identity=Encoding.UTF8.GetBytes(xml);
        var rows=new byte[544];
        var name=Encoding.UTF8.GetBytes(Pak.PathKey);
        Buffer.BlockCopy(name,0,rows,0,name.Length);
        byte[] data=compression==0?graph:compression==1?Bin.Compress(graph):Bin.Literals(graph);
        Bin.Set(rows,256,40);rows[263]=(byte)compression;
        Bin.Set(rows,264,data.Length);Bin.Set(rows,268,compression==0?0:graph.Length);
        var meta=Encoding.UTF8.GetBytes("Mods/Fixture/meta.lsx");
        Buffer.BlockCopy(meta,0,rows,272,meta.Length);
        Bin.Set(rows,528,40+data.Length);Bin.Set(rows,536,identity.Length);
        var packed=Bin.Literals(rows);
        using(var w=new BinaryWriter(File.Create(other))){
            w.Write(Encoding.ASCII.GetBytes("LSPK"));w.Write(18);
            w.Write((long)(40+data.Length+identity.Length));w.Write(packed.Length+8);
            w.Write((byte)0);w.Write((byte)priority);w.Write(new byte[16]);w.Write((short)1);
            w.Write(data);w.Write(identity);
            w.Write(2);w.Write(packed.Length);w.Write(packed);
        }
    }
    static void WaitForScan(Window f){
        var flag=typeof(Window).GetField("busy",BindingFlags.Instance|BindingFlags.NonPublic);
        for(int i=0;i<2400 && (bool)flag.GetValue(f);++i){Application.DoEvents();System.Threading.Thread.Sleep(10);}
        Bin.Need(!(bool)flag.GetValue(f));
    }
    static void Picture(string name,bool chinese,bool runMerge=false) {
        AppCore.Chinese=chinese;
        using(var f=new Window()){
            f.Opacity=0;f.ShowInTaskbar=false;f.Show();Application.DoEvents();
            WaitForScan(f);
            if(runMerge){
                var confirm=f.Controls.OfType<CheckBox>().Single();
                var apply=f.Controls.OfType<Button>().Single(x=>x.Text=="Try merging (irreversible)");
                var refresh=f.Controls.OfType<Button>().Single(x=>x.Text=="Scan again");
                var notes=f.Controls.OfType<Panel>().Single().Controls.OfType<Label>();
                Check(confirm.Visible && !confirm.Checked && !apply.Enabled &&
                    f.Controls.OfType<Label>().Any(x=>x.Visible && x.Text.Contains(AppCore.OutputName)),
                    "unchecked inline confirmation and standard output preview");
                apply.PerformClick();
                Check(Bin.HashFile(main)==sourceStamp,"no write without inline confirmation");
                confirm.Checked=true;
                Check(apply.Enabled,"inline confirmation enables merge");
                refresh.PerformClick();WaitForScan(f);
                Check(!confirm.Checked && !apply.Enabled,"rescan clears inline confirmation");
                confirm.Checked=true;apply.PerformClick();WaitForScan(f);
                Check(!confirm.Visible && !apply.Enabled && notes.Any(x=>x.Text.Contains("a few “!” (ASCII 33)")),
                    "inline merge completes and shows short filename hint in the same window");
            }
            using(var img=new Bitmap(f.Width,f.Height)){
                f.DrawToBitmap(img,new Rectangle(0,0,img.Width,img.Height));img.Save(Path.Combine(home,name+".png"));
            }
        }
        AppCore.Chinese=false;
    }
    static void MaximumPriority(byte[] a){
        Invalid("priority below zero",()=>Compatibility.Priority(-1));
        Invalid("priority above byte range",()=>Compatibility.Priority(256));
        Check(Enumerable.Range(0,255).All(i=>Compatibility.Priority(i)==Math.Max(34,i+1)),
            "priorities 0 through 254 keep the existing policy");
        MakePak(a,254,0);
        Scan lower=Read();
        Check(lower.CanBuild && lower.Priority==255 && !lower.PriorityTie &&
            !lower.Report().Contains("maximum") && !lower.Report().Contains("ASCII"),
            "priority 254 yields 255 without a prefix or tie warning");
        MakePak(a,255,0);
        Invalid("254 to 255 requires new consent even for identical output priority",()=>AppCore.Change(lower));
        string prefix="!!!FindSteed-Ride - Compatible Version.pak";
        string path=Path.Combine(mods,AppCore.OutputName);
        string otherHash=Bin.HashFile(other),profileHash=Bin.HashFile(profile);
        var tie=Read();
        Check(tie.CanBuild && tie.PriorityTie && tie.Priority==255 &&
            tie.OutputStamp==lower.OutputStamp,"maximum priority uses the same validated graph");
        Check(tie.Report().Contains("maximum") && !tie.Report().Contains("ASCII") &&
            tie.Report().Contains("255") && tie.Report().Contains(AppCore.OutputName),
            "tie visible with normal output before confirmation");
        AppCore.Chinese=true;
        Check(Read().Report().Contains("最高包优先级") && !Read().Report().Contains("ASCII"),
            "Chinese priority warning without premature filename hint");
        Picture("maximum-zh",true);Picture("maximum-en",false);
        Check(Bin.HashFile(main)==sourceStamp && !File.Exists(path) && Bin.HashFile(other)==otherHash,
            "maximum priority scan is read-only");
        MakePak(a,254,0);
        Invalid("255 to 254 also invalidates review",()=>AppCore.Change(tie));
        MakePak(Edit(a,g=>Seq(g,0)["OutFlowIndex"].Num=1),255,0);
        Check(!Read().CanBuild,"maximum priority cannot bypass graph checks");
        MakePak(a,255,0);
        Directory.CreateDirectory(path);
        Check(!Read().CanBuild && Read().Title.Contains("already in use"),"output directory protected at priority 255");
        Invalid("target claimed during review at 255",()=>AppCore.Change(tie));
        Directory.Delete(path);
        var locked=AppCore.Find(mods,profile,true);
        bool collision=false;
        try{LocalFiles.Commit(locked,delegate{File.WriteAllText(path,"reserved");});}
        catch(System.ComponentModel.Win32Exception){collision=true;}
        Check(collision && File.ReadAllText(path)=="reserved" && Bin.HashFile(main)==sourceStamp &&
            Directory.GetFiles(mods,"*.tmp").Length==0,"priority 255 collision at publish preserves existing files");
        File.Delete(path);
        Picture("completed-maximum-en",false,true);
        var merged=new Pak(path);
        Check(merged.Priority==255 && Bin.Hash(merged.Graph)==tie.OutputStamp && !File.Exists(main) &&
            Directory.GetFiles(mods,"*.pak").Length==2 && !File.Exists(Path.Combine(mods,prefix)),
            "maximum priority commit never adds a prefix");
        Check(Bin.HashFile(other)==otherHash && Bin.HashFile(profile)==profileHash,
            "maximum priority merge preserves partner and profile");
        var after=Read();
        Check(after.Installed && after.Main.Marked && !after.CanBuild && after.Message.Contains("a few “!” (ASCII 33)") &&
            !after.Message.Contains("\n"),"short English hint on rescan");
        AppCore.Chinese=true;
        var zh=Read();
        Check(zh.Message.Contains("加几个 “!” (ASCII 33)") && !zh.Message.Contains("\n"),"short Chinese hint on rescan");
        Picture("installed-maximum-en",false);Picture("installed-maximum-zh",true);
        string manual=Path.Combine(mods,prefix);
        File.Move(path,manual);
        var renamed=Read();
        Check(renamed.Main.Marked && !renamed.CanBuild && !renamed.Message.Contains("ASCII"),
            "manually renamed output stays marked without repeated hint");
        File.Delete(manual);File.Copy(originalPath,main);
    }
    static void ReadsAndWrites(byte[] a,byte[] b){
        File.Copy(originalPath,main);
        MakePak(a,71,1);Profile(true);
        var scan=Read();
        Check(scan.CanBuild && scan.Priority==72,"dynamic package priority");
        CheckSafety(a);
        typeof(AppCore).GetField("Folder",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,mods);
        Picture("compatible-zh",true);Picture("compatible-en",false);
        File.AppendAllText(profile," ");
        bool staleProfile=false;
        try{AppCore.Change(scan);}catch(InvalidDataException){staleProfile=true;}
        Check(staleProfile && Bin.HashFile(main)==sourceStamp,"profile changed during review");
        Profile(true);MakePak(b,71,2);
        bool changed=false;
        try{AppCore.Change(scan);}catch(InvalidDataException){changed=true;}
        Check(changed && Bin.HashFile(main)==sourceStamp,"changed since preview");
        MaximumPriority(a);
        MakePak(Edit(a,g=>Seq(g,0)["OutFlowIndex"].Num=1),5,1);
        Check(!Read().CanBuild,"overlap blocks apply");Picture("conflict-zh",true);
        MakePak(a,71,0);Profile(false);Check(!Read().CanBuild,"disabled file");
        Profile(true);string extra=Path.Combine(mods,"extra.pak");
        File.Copy(other,extra);Check(!Read().CanBuild,"ambiguous active files");
        File.WriteAllText(extra,"broken");Check(!Read().CanBuild,"unreadable file");File.Delete(extra);
        File.WriteAllText(profile,"<invalid>");Check(!Read().CanBuild,"invalid profile");Profile(true);
        File.WriteAllText(profile,File.ReadAllText(profile).Replace(AppCore.ModuleId,Guid.Empty.ToString()));
        Check(!Read().CanBuild,"different profile UUID rejected");Profile(true);
        if(alternatePak!=null) {
            var beforeUpdate=Read();
            File.Copy(alternatePak,main,true);string incoming=Bin.HashFile(main);
            var updated=Read();
            Check(beforeUpdate.CanBuild && updated.CanBuild && incoming!=sourceStamp && updated.OutputStamp==beforeUpdate.OutputStamp,"two package builds share one supported graph");
            bool swapped=false;
            try{AppCore.Change(beforeUpdate);}catch(InvalidDataException){swapped=true;}
            Check(swapped && Bin.HashFile(main)==incoming,"main package changed during review");
            File.Copy(originalPath,main,true);
        }
        string target=Path.Combine(mods,AppCore.OutputName);
        var stable=Read();string checksum=Bin.HashFile(other),profileStamp=Bin.HashFile(profile);
        Check(stable.Message.Contains("Irreversible") && stable.Message.Contains("Nexus Mods"),"one-way warning before apply");
        Directory.CreateDirectory(target);
        bool occupied=false;
        try{AppCore.Change(stable);}catch(InvalidDataException){occupied=true;}
        Check(occupied && Bin.HashFile(main)==sourceStamp && Directory.Exists(target),"output name claimed during review");
        Directory.Delete(target);
        File.WriteAllText(target,"unrelated");
        Check(!Read().CanBuild && File.ReadAllText(target)=="unrelated","never overwrite an existing file");
        File.Delete(target);
        AppCore.Change(stable);
        var installed=Read();
        Check(!installed.CanBuild && installed.Main.Marked && !installed.Message.Contains("ASCII"),
            "repeat merge blocked and no tie hint after a regular merge");
        Check(File.Exists(target) && !File.Exists(main) && Directory.GetFileSystemEntries(mods).Length==2,"renamed, no backup or temporary package");
        var merged=new Pak(target);
        Check(merged.Priority==72 && Bin.Hash(merged.Graph)==stable.OutputStamp,"merged graph and priority");
        Check(merged.Meta.SequenceEqual(AppCore.Label(new Pak(originalPath).Meta)) && Encoding.UTF8.GetString(merged.Meta).Contains("Compatible Version"),"manager name marked");
        Check(Bin.HashFile(other)==checksum && Bin.HashFile(profile)==profileStamp,"partner and profile unchanged");
        Picture("merged-zh",true);
        File.Move(target,main);
        var renamed=Read();
        Check(renamed.Main.Marked && !renamed.CanBuild,"metadata blocks a second merge even after renaming");
    }
    static byte[] ExpandedRiding(){
        return Edit(stock,root=>{
            root["BuildID"].Value=Guid.NewGuid().ToByteArray();
            var weight=root.Group("Variables").First(n=>n.Get("Name")!=null && n["Name"].Text=="RideProbe_Weight").Copy();
            weight["Index"].Num=root.Group("Variables").Count();
            weight["ID"].Value=Guid.NewGuid().ToByteArray();weight["Name"].Value=Encoding.UTF8.GetBytes("RP_TestWeight\0");
            Add(root,"Variables",weight);
            var pose=root.Group("StackVariables").Last(n=>n.Get("ID")!=null && n["Type"].Value[0]==5).Copy();
            pose["Index"].Num=root.Group("StackVariables").Count()-32768;
            pose["ID"].Value=Guid.NewGuid().ToByteArray();Add(root,"StackVariables",pose);
            var slot=root.Group("Sequences").Last();
            var output=slot.Group("OutputVariables").Single()["Object"];
            var bone=root.Group("Nodes").Skip(2448).First(n=>n["Type"].Text=="GrannyNode_TransformBone" && n["Slot"].Text=="RP_Mount").Copy();
            bone["ID"].Num=root.Group("Nodes").Count();
            var input=bone.Group("InputSockets").ToArray();
            input[3]["Object"].Num=output.Num;input[4]["Object"].Num=weight["Index"].Num;
            bone.Group("OutputSockets").Single()["Object"].Num=pose["Index"].Num;
            Add(root,"Nodes",bone);output.Num=pose["Index"].Num;
            var words=new List<int>{2,bone["ID"].Num,261,261};
            for(int j=0;j<6;j++)words.AddRange(new[]{j%5,1});
            words.AddRange(bone.Args());words.Add(0);
            var encoded=words.SelectMany(x=>BitConverter.GetBytes(checked((short)x))).ToArray();
            foreach(var field in slot.All().Where(f=>f.Name=="CodePage" || f.Name=="CodePageDebug"))
                field.Value=field.Value.Take(field.Value.Length-2).Concat(encoded).ToArray();
        });
    }
    static void BadSource(string label,Action<Node> update){
        bool rejected=false;
        try{Compatibility.Merge(Edit(stock,update),pristine);}catch(InvalidDataException){rejected=true;}
        Check(rejected,"rejected Find Steed edit / "+label);
    }
    static void CheckRidingChanges(byte[] partner){
        Check(NativeLayout.Signature(new Graph(original).Root)==Compatibility.GameLayout,"normalized game baseline");
        var expanded=ExpandedRiding();
        var source=new Graph(expanded).Root;
        var rebuilt=new Graph(Compatibility.Merge(expanded,original)).Root;
        rebuilt["BuildID"].Value=source["BuildID"].Value;
        Check(source.Same(rebuilt),"new weight, stack pose, bone, calls and output round trip");
        var merged=new Graph(Compatibility.Merge(expanded,partner)).Root;
        var last=merged.Group("Nodes").Last();
        Check(merged.Group("Variables").Last()["Name"].Text=="RP_TestWeight"
            && last.Group("InputSockets").Last()["Object"].Num==merged.Group("Variables").Count()-1
            && last.Group("OutputSockets").Single()["Object"].Num==merged.Group("StackVariables").Count()-32769,
            "source and partner advance independently");
        bool repeat=false;try{Compatibility.Merge(Compatibility.Merge(expanded,partner),pristine);}catch(InvalidDataException){repeat=true;}
        Check(repeat,"unlabelled prior merge rejected");
        BadSource("valid ID but wrong socket type",g=>{
            var n=g.Group("Nodes").ElementAt(2448);
            var arg=n.Group("InputSockets").First()["Object"];
            int prev=arg.Num;arg.Num=1794;
            foreach(var page in Seq(g,0).All().Where(f=>f.Name=="CodePage" || f.Name=="CodePageDebug")){
                byte[] b=page.Value;
                for(int i=0;i+36<=b.Length;i+=2){
                    if(Bin.H(b,i)==2 && Bin.H(b,i+2)==2448 && Bin.H(b,i+32)==prev)Bin.SetH(b,i+32,1794);
                }
            }
        });
        BadSource("wrong mount slot",g=>g.Group("Nodes").ElementAt(2481)["Slot"].Value=Encoding.UTF8.GetBytes("Unknown\0"));
        BadSource("extra game edit",g=>Seq(g,10)["OutFlowIndex"].Num=19);
        BadSource("unknown opcode",g=>Seq(g,710).All().First(f=>f.Name=="CodePage").Value[0]=9);
        BadSource("wrong call arity",g=>Seq(g,710).All().First(f=>f.Name=="CodePage").Value[4]^=1);
        BadSource("changed socket range",g=>Seq(g,710).All().First(f=>f.Name=="CodePage").Value[8]^=1);
        BadSource("invalid slot target",g=>g.Group("Slots").Last()["Sequence"].Num=1);
        BadSource("unexpected sequence",g=>Add(g,"Sequences",Seq(g,710).Copy()));
        BadSource("dangling index",g=>g.Group("Nodes").Last().Group("InputSockets").First()["Object"].Num=30000);
        BadSource("missing debug terminator",g=>{var b=Seq(g,710).All().First(f=>f.Name=="CodePageDebug").Value;b[b.Length-1]=1;});
        BadSource("invalid main reference",g=>g.Group("Nodes").Last(n=>n.Get("MainSequence")!=null)["MainSequence"].Num=710);
        BadSource("duplicate variable",g=>g.Group("Variables").Last()["Name"].Value=Encoding.UTF8.GetBytes("RideProbe_Weight\0"));
        BadSource("unknown node kind",g=>g.Group("Nodes").Last()["Type"].Value=Encoding.UTF8.GetBytes("Unknown\0"));
        BadSource("idle edited outside known site",g=>Seq(g,675).All().First(f=>f.Name=="CodePage").Value[0]^=1);
    }
    static string originalPath,sourceStamp,alternatePak;
    [STAThread]static void Main(string[] args){
        if(args.Length!=3 && args.Length!=4)throw new ArgumentException("Expected original PAK, original game graph, new test directory");
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);AppCore.Chinese=false;
        home=Path.GetFullPath(args[2]);if(Directory.Exists(home))throw new IOException("Use a new output directory.");
        mods=Path.Combine(home,"Mods");Directory.CreateDirectory(mods);
        main=Path.Combine(mods,"FindSteed-Ride.pak");other=Path.Combine(mods,"Fixture.pak");
        profile=Path.Combine(home,"PlayerProfiles","Public","modsettings.lsx");
        Directory.CreateDirectory(Path.GetDirectoryName(profile));
        originalPath=args[0];sourceStamp=Bin.HashFile(originalPath);alternatePak=args.Length==4?args[3]:null;
        stock=new Pak(originalPath).Graph;original=File.ReadAllBytes(args[1]);pristine=new Graph(original).Serialize();
        var stockNode=new Graph(stock).Root;
        var rebuilt=new Graph(Compatibility.Merge(stock,original)).Root;
        rebuilt["BuildID"].Value=stockNode["BuildID"].Value;
        Check(rebuilt.Same(stockNode),"appending to the compressed game graph reproduces every original field");
        byte[] a=Expand(1),b=Expand(4);
        foreach(var host in new[]{a,b}){
            var before=new Graph(host).Root;
            var bytes=Compatibility.Merge(stock,host);
            var after=new Graph(bytes).Root;
            Check(Compatibility.Merge(stock,host).SequenceEqual(bytes),"deterministic output");
            Check(after.Group("Variables").ElementAt(before.Group("Variables").Count())["Name"].Text=="RideProbe_Weight","rider offset follows graph");
            Check(after.Group("Slots").Last()["Sequence"].Num==before.Group("Sequences").Count(),"remapped slot");
            foreach(var g in new[]{"Variables","StackVariables","Nodes","Sequences","ExternalGroup","EventMap","Slots"}){
                var left=before.Group(g).ToArray();var right=after.Group(g).ToArray();
                for(int i=0;i<left.Length;i++)if(g!="Sequences" || (i!=0 && i!=675))Bin.Need(left[i].Same(right[i]));
            }
            Check(true,"all independent records preserved");
        }
        Check(!Compatibility.Merge(stock,a).SequenceEqual(Compatibility.Merge(stock,b)),"distinct valid inputs yield distinct outputs");
        var alternate=Edit(a,g=>{
            g["BuildID"].Value=Guid.NewGuid().ToByteArray();
            var v=g.Group("Variables").Last();
            v["Name"].Value=Encoding.UTF8.GetBytes("AnotherTestValue\0");
            v["ID"].Value=Guid.NewGuid().ToByteArray();
        });
        var changedGraph=new Graph(Compatibility.Merge(stock,alternate));
        Check(changedGraph.Root.Group("Variables").Any(n=>n.Get("Name")!=null && n["Name"].Text=="AnotherTestValue"),
            "a new build with a different symbol and unchanged counts is accepted");
        var collision=Edit(a,g=>g.Group("Variables").Last()["Name"].Value=Encoding.UTF8.GetBytes("GL_Q_PinkyFinger3_L\0"));
        ExpectFailure("conflicting input after equal-size edit",collision,"Duplicate variable");
        var slotVariant=Edit(a,g=>{
            int slotIndex=g.Group("Sequences").Count();
            var seq=Seq(g,0).Copy();seq["Index"].Num=slotIndex;Add(g,"Sequences",seq);
            var slot=g.Group("Slots").Last().Copy();
            slot["Name"].Value=Encoding.UTF8.GetBytes("ExtraTestSlot\0");slot["Sequence"].Num=slotIndex;
            Add(g,"Slots",slot);
            var entry=Seq(g,0).Group("Slots").Last().Copy();entry["Slots"].Value=slot["Name"].Value;
            Seq(g,0).Kids.Add(entry);
        });
        Check(new Graph(Compatibility.Merge(stock,slotVariant)).Root.Group("Slots").Count()==9,"additional local slot");
        ExpectFailure("already contains riding extension",stock,"Duplicate variable");
        ExpectFailure("duplicate name",Edit(a,g=>g.Group("Variables").Last()["Name"].Value=Encoding.UTF8.GetBytes("RideProbe_Weight\0")),"Duplicate variable");
        ExpectFailure("duplicate ID",Edit(a,g=>g.Group("Variables").Last()["ID"].Value=stockNode.Group("Variables").Last()["ID"].Value),"collision");
        Rejected("wrong skeleton",g=>g["CompatibleVisual"].Value[0]^=1,"skeleton");
        Rejected("wrong version",g=>g["Version64"].Value[0]^=1,"version");
        Rejected("broken node ID",g=>g.Group("Nodes").Last()["ID"].Num=2,"index order");
        Rejected("changed variable type",g=>g.Group("Variables").First()["Type"].Value[0]^=1,"identity");
        Rejected("wrong output",g=>Seq(g,0).Group("OutputVariables").Single()["Object"].Num=0,"sequence 0");
        Rejected("main bytecode",g=>Seq(g,0).All().First(f=>f.Name=="CodePage").Value[2]^=1,"sequence 0");
        Rejected("idle debug stream",g=>Seq(g,675).All().First(f=>f.Name=="CodePageDebug").Value[2]^=1,"sequence 675");
        Rejected("missing slot",g=>g.Kids.Remove(g.Group("Slots").Last()),"Missing base entries");
        Rejected("sequence type changed",g=>Seq(g,5)["Type"].Value=Encoding.UTF8.GetBytes("UnrelatedType\0"),"identity");
        Rejected("invalid shared variable",g=>g.Group("StackVariables").ElementAt(204).Kids.Add(g.Group("Variables").First().Kids.First().Copy()),"Shared base variable");
        Rejected("slot collision",g=>g.Group("Slots").Last()["Name"].Value=Encoding.ASCII.GetBytes("RP_Mount\0"),"slot");
        Rejected("dangling socket",g=>g.Group("Nodes").First().All().First(f=>f.Name=="Object").Num=30000,"out of range");
        Rejected("broken stream",g=>Seq(g,12).All().First(f=>f.Name=="CodePage").Value=new byte[]{1,1},"terminator");
        ExpectFailure("truncated",pristine.Take(pristine.Length-1).ToArray(),"");
        byte[] damaged=(byte[])pristine.Clone();Bin.Set(damaged,64+Bin.I(damaged,16)+Bin.I(damaged,32)+8,0);
        ExpectFailure("cyclic attribute",damaged,"");
        Rejected("mistyped instruction stream",g=>Seq(g,12).All().First(f=>f.Name=="CodePage").Type=22,"terminator");
        Rejected("invalid object type",g=>g.All().First(f=>f.Name=="Object" && f.Type==2).Type=1,"");
        CheckRidingChanges(a);
        ReadsAndWrites(a,b);
        Console.WriteLine("PASS "+passed+" checks");
    }
}
}
