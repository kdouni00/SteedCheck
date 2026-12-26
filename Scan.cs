using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
namespace SteedBuilder {
internal class Item {
    internal string Path,Name,Module,Note,PackageStamp;
    internal bool? Enabled;
    internal bool IsSteed,Marked,Unreadable;
    internal int Modules,Priority;
}
internal class Scan {
    internal string Folder,Profile;
    internal int Count;
    internal List<Item> Items=new List<Item>();
    internal Item Main,Partner; internal bool CanBuild; internal string Title,Message;
    internal string InputStamp,OutputStamp,ProfileStamp;
    internal int Priority;
    internal byte[] Output;
    internal string Report(){
        return Title+Environment.NewLine+Message+Environment.NewLine+Folder+Environment.NewLine+
            String.Join(Environment.NewLine,Items.Select(i=>AppCore.State(i)+"  "+i.Name+"  "+i.Note));
    }
}
internal static class AppCore {
    internal const string Marker="Compatible Version";
    internal const string OutputName="FindSteed-Ride - Compatible Version.pak";
    internal const string ModuleId="8c41c42e-fa33-4827-8128-bff75e24a091";
    internal static bool Chinese=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="zh";
    internal static string T(string zh,string en){return Chinese?zh:en;}
    static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static readonly string Folder=System.IO.Path.Combine(Local,"Larian Studios","Baldur's Gate 3","Mods");
    static XDocument CheckModule(byte[] content,out XElement title){
        Bin.Need(content.Length<=1024*1024);
        using(var xml=System.Xml.XmlReader.Create(new MemoryStream(content,false),new System.Xml.XmlReaderSettings {
            DtdProcessing=System.Xml.DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1024*1024
        })) {
            var doc=XDocument.Load(xml,LoadOptions.PreserveWhitespace);
            var module=doc.Descendants("node").Single(n=>(string)n.Attribute("id")=="ModuleInfo");
            foreach(string key in new[]{"UUID","Folder","Name","Version64"})
                Bin.Need(module.Elements("attribute").Count(x=>(string)x.Attribute("id")==key)==1);
            Bin.Need(Field(module,"Folder")=="RideProbe" && String.Equals(Field(module,"UUID"),ModuleId,StringComparison.OrdinalIgnoreCase));
            title=module.Elements("attribute").Single(x=>(string)x.Attribute("id")=="Name");
            Bin.Need(!String.IsNullOrWhiteSpace((string)title.Attribute("value")));
            return doc;
        }
    }
    internal static byte[] Label(byte[] meta) {
        XElement title,check;
        var doc=CheckModule(meta,out title);
        string value=(string)title.Attribute("value");
        Bin.Need(value.IndexOf(Marker,StringComparison.OrdinalIgnoreCase)<0);
        title.SetAttributeValue("value",value+" · "+Marker);
        using(var data=new MemoryStream()){
            using(var writer=System.Xml.XmlWriter.Create(data,new System.Xml.XmlWriterSettings {
                Encoding=new UTF8Encoding(false),NewLineHandling=System.Xml.NewLineHandling.Entitize,Indent=false
            }))doc.Save(writer);
            byte[] result=data.ToArray();
            var loaded=CheckModule(result,out check);
            Bin.Need(XNode.DeepEquals(loaded,doc));
            return result;
        }
    }
    static string Field(XElement e,string key) {
        var a=e.Elements("attribute").FirstOrDefault(x=>(string)x.Attribute("id")==key);
        return a==null?null:(string)a.Attribute("value");
    }
    static Dictionary<string,string> Enabled(string file,out string stamp){
        stamp=null;
        if(!File.Exists(file) || new FileInfo(file).Length>16000000)return null;
        byte[] content=File.ReadAllBytes(file);
        stamp=Bin.Hash(content);
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        using(var xml=System.Xml.XmlReader.Create(new MemoryStream(content,false),new System.Xml.XmlReaderSettings {
            DtdProcessing=System.Xml.DtdProcessing.Prohibit,XmlResolver=null,CloseInput=true,MaxCharactersInDocument=16000000
        })) {
            foreach(var e in XDocument.Load(xml).Descendants("node").Where(n=>(string)n.Attribute("id")=="ModuleShortDesc")) {
                var f=Field(e,"Folder");
                if(String.Equals(f,"RideProbe",StringComparison.OrdinalIgnoreCase))
                    Bin.Need(!result.ContainsKey(f) && String.Equals(Field(e,"UUID"),ModuleId,StringComparison.OrdinalIgnoreCase));
                if(!String.IsNullOrEmpty(f))result[f]=Field(e,"Name")??f;
            }
        }
        return result.Count==0?null:result;
    }
    internal static string State(Item i) {
        if(i.Unreadable)return T("读取失败","Unreadable");
        if(!i.Enabled.HasValue)return T("未知","Unknown");
        return i.Enabled.Value?T("已启用","Enabled"):T("未启用","Disabled");
    }
    // Read module identity here. Decode graphs only after ruling out
    // disabled modules, multiple active overrides and ambiguous packages.
    static Item Inspect(string path,Dictionary<string,string> active) {
        var item=new Item{Path=path,Name=Path.GetFileName(path)};
        try {
            var mods=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int hits=0,graph=-1,meta=-1;
            using(var f=File.OpenRead(path))using(var r=new BinaryReader(f)) {
                byte[] h;byte[] rows=Pak.DirectoryRows(r,out h);
                item.Priority=h[21];
                for(int p=0;p<rows.Length;p+=272) {
                    if((rows[p]|32)!='m' && (rows[p]|32)!='p')continue;
                    string key=Pak.Key(rows,p);
                    if(String.Equals(key,Pak.PathKey,StringComparison.OrdinalIgnoreCase)){++hits;graph=p;}
                    if(key.StartsWith("Mods/",StringComparison.OrdinalIgnoreCase)&&key.EndsWith("/meta.lsx",StringComparison.OrdinalIgnoreCase)) {
                        var parts=key.Split('/');if(parts.Length==3)mods.Add(parts[1]);
                        if(key==Pak.MetaKey)meta=p;
                    }
                }
                if(hits==0)return null;
                Bin.Need(hits==1);
                item.Module=String.Join(", ",mods);
                item.Modules=mods.Count;
                if(active!=null && mods.Count>0)item.Enabled=mods.Any(x=>active.ContainsKey(x));
                item.IsSteed=mods.Count==1 && mods.Contains("RideProbe");
                if(item.IsSteed) {
                    Bin.Need(f.Length<256*1024*1024 && meta>=0 && Pak.Key(rows,graph)==Pak.PathKey);
                    Pak.CheckLayout(r,h,rows,graph,meta);
                    XElement title;
                    CheckModule(Pak.ReadGraph(r,h,rows,meta),out title);
                    item.Marked=((string)title.Attribute("value")).IndexOf(Marker,StringComparison.OrdinalIgnoreCase)>=0
                        || item.Name.IndexOf(Marker,StringComparison.OrdinalIgnoreCase)>=0;
                    f.Position=0;
                    using(var sha=System.Security.Cryptography.SHA256.Create())
                        item.PackageStamp=BitConverter.ToString(sha.ComputeHash(f)).Replace("-","");
                }
            }
            item.Note=T("包含目标蓝图","Contains character graph");
            if(item.Marked)item.Note=T("兼容版，不能重复合并","Already merged");
            else if(item.IsSteed)item.Note=T("寻获坐骑主包","Find Steed main package");
            else if(item.Enabled==false)item.Note=T("未参与本次判断","Not active");
            else if(mods.Count!=1)item.Note=T("模块归属不明确","Ambiguous module");
            return item;
        }catch(Exception){
            item.Unreadable=true;item.Note=T("包目录异常，暂停合并","Archive directory error");return item;
        }
    }
    static byte[] ReadInput(BinaryReader reader,int expectedPriority) {
        byte[] h;byte[] rows=Pak.DirectoryRows(reader,out h);
        Bin.Need(h[21]==expectedPriority);
        int entry=-1;
        for(int p=0;p<rows.Length;p+=272) {
            if(!String.Equals(Pak.Key(rows,p),Pak.PathKey,StringComparison.OrdinalIgnoreCase))continue;
            Bin.Need(entry==-1);entry=p;
        }
        Bin.Need(entry>=0);
        return Pak.ReadGraph(reader,h,rows,entry);
    }
    static void Plan(Scan s,bool retain) {
        try {
            if(s.Partner.Modules!=1)throw new InvalidDataException(T("同一包包含多个模块，无法确认蓝图归属。","Multiple modules in one package. Cannot identify the owner."));
            s.Priority=Compatibility.Priority(s.Partner.Priority);
            byte[] candidate;
            using(var f=new BinaryReader(File.OpenRead(s.Partner.Path)))candidate=ReadInput(f,s.Partner.Priority);
            var main=new Pak(s.Main.Path);
            Bin.Need(Bin.Hash(main.Data)==s.Main.PackageStamp);
            byte[] graph=Compatibility.Merge(main.Graph,candidate);
            // Computed per scan, never compared against a list of allowed files.
            s.InputStamp=Bin.Hash(candidate);
            s.OutputStamp=Bin.Hash(graph);
            if(retain)s.Output=graph;
            s.Partner.Note=T("结构检查通过","Structure verified");
            s.CanBuild=true;
            s.Title=T("可合并这两份角色蓝图","Ready to merge");
            s.Message=T("此操作不可逆。合并会替换主包且不保留备份。恢复原版需从 Nexus Mods 重新下载。",
                "Irreversible. Merging replaces Find Steed without a backup. Download it again from Nexus Mods to get the original.");
        }catch(Exception ex){
            s.Title=T("无法安全合并","Cannot safely merge");
            string detail=ex is InvalidDataException && !ex.Message.StartsWith("Unsupported layout",StringComparison.Ordinal)
                ?ex.Message:T("文件格式不受支持或内容不完整。","Unsupported or incomplete graph data.");
            if(detail.Length>150)detail=detail.Substring(0,147)+"...";
            s.Message=detail;
        }
    }
    internal static Scan Find(string folder,string profile,bool retain=false){
        var s=new Scan{Folder=Path.GetFullPath(folder),Profile=profile};
        if(!Directory.Exists(folder)) {
            s.Title=T("没有找到 Mods 文件夹","Mods folder not found");s.Message=T("请检查游戏的 Mods 文件夹。","Check your game's Mods folder.");return s;
        }
        Dictionary<string,string> active=null;
        try {active=Enabled(profile,out s.ProfileStamp);}catch(Exception){}
        foreach(var file in Directory.GetFiles(s.Folder,"*.pak",SearchOption.TopDirectoryOnly).OrderBy(n=>n)) {
            ++s.Count;
            var row=Inspect(file,active);if(row!=null)s.Items.Add(row);
        }
        var mains=s.Items.Where(i=>i.IsSteed).ToArray();
        var others=s.Items.Where(i=>!i.IsSteed && i.Enabled==true).ToArray();
        var pending=s.Items.Any(i=>i.Unreadable || !i.Enabled.HasValue);
        s.Main=mains.Length==1?mains[0]:null;
        s.Partner=others.Length==1?others[0]:null;
        if(active==null || pending) {
            s.Title=T("有文件需要核对","Scan incomplete");
            s.Message=active==null?T("没找到可用的加载列表，仅显示文件命中。","No usable modsettings.lsx. Showing file matches only."):T("部分包未能验证，请先检查列表中的提示。","Some packages could not be verified. Check the list below.");
        }else if(mains.Length>1) {
            s.Title=T("找到多份寻获坐骑","Multiple copies of Find Steed");s.Message=T("请在 Mods 里只保留一份主包，再重新扫描。","Keep a single main package in Mods and scan again.");
        }else if(s.Main==null || s.Main.Enabled!=true) {
            s.Title=T("寻获坐骑未启用","Find Steed is not enabled");s.Message=T("先安装并启用寻获坐骑，再重新扫描。","Install and enable Find Steed, then scan again.");
        }else if(s.Main.Marked) {
            s.Title=T("已安装兼容版","Compatible Version installed");
            s.Message=T("不能重复合并。更换输入或恢复原版时，请移除兼容版，从 Nexus Mods 重新安装主包。",
                "Cannot merge twice. For a new merge or the original, remove the Compatible Version and reinstall Find Steed from Nexus Mods.");
        }else if(File.Exists(Path.Combine(s.Folder,OutputName)) || Directory.Exists(Path.Combine(s.Folder,OutputName))) {
            s.Title=T("输出名称已占用","Output name already in use");
            s.Message=T("已有同名文件或目录，工具不会覆盖它。","The existing file or folder will not be overwritten.");
        }else if(others.Length>1) {
            s.Title=T("多个模组覆盖角色蓝图","Multiple active overrides");s.Message=T("只支持一份启用的覆盖包。","Only one active override is supported.");
        }else if(others.Length==0) {
            s.Title=T("没有发现蓝图冲突","No active graph conflict");s.Message=T("只有寻获坐骑使用这份角色蓝图，无需处理。","Only Find Steed uses this character graph. No action needed.");
        }else Plan(s,retain);
        return s;
    }
    static void CheckIdle(){
        foreach(string name in new[]{"bg3","bg3_dx11","BG3ModManager"}) {
            var p=Process.GetProcessesByName(name);
            foreach(var entry in p)entry.Dispose();
            if(p.Length>0)throw new InvalidOperationException(T("请先关闭游戏及模组管理器。","Close the game and mod manager first."));
        }
    }
    static void Changed(){
        throw new InvalidDataException(T("文件或启用状态已改变，请重新扫描。","Input files or activation changed. Scan again."));
    }
    internal static void Change(Scan shown) {
        CheckIdle();
        if(shown==null || !shown.CanBuild)Changed();
        using(var guard=new System.Threading.Mutex(false,@"Local\FindSteed-SteedCheck-Write")) {
            bool entered;
            try{entered=guard.WaitOne(0);}catch(System.Threading.AbandonedMutexException){entered=true;}
            if(!entered)throw new InvalidOperationException(T("已有窗口正在写入，请稍后再试。","Another window is updating the package."));
            try{Commit(shown);}finally{guard.ReleaseMutex();}
        }
    }
    static void Commit(Scan shown) {
        var s=Find(shown.Folder,shown.Profile,true);
        if(!s.CanBuild || s.Main.Path!=shown.Main.Path || s.Main.PackageStamp!=shown.Main.PackageStamp ||
            s.Partner.Path!=shown.Partner.Path || s.InputStamp!=shown.InputStamp || s.OutputStamp!=shown.OutputStamp ||
            s.Priority!=shown.Priority || s.ProfileStamp!=shown.ProfileStamp)Changed();
        string source=s.Main.Path,output=Path.Combine(s.Folder,OutputName);
        Bin.Need((File.GetAttributes(source)&FileAttributes.ReparsePoint)==0);
        string stage=Path.Combine(s.Folder,"SteedCheck-"+Guid.NewGuid().ToString("N")+".tmp");
        string original=s.Main.PackageStamp;
        using(var profile=File.OpenRead(s.Profile))
        using(var partner=new BinaryReader(File.OpenRead(s.Partner.Path))){
            if(Bin.HashFile(s.Profile)!=s.ProfileStamp || Bin.Hash(ReadInput(partner,s.Partner.Priority))!=s.InputStamp)Changed();
            try{
                var own=new Pak(source);
                own.Save(stage,s.Output,s.Priority,original);
                CheckIdle();
                if(Bin.HashFile(source)!=original || File.Exists(output) || Directory.Exists(output))Changed();
                // Reserve the final name without clobbering another file. If
                // publication fails, undo only the rename of our intact input.
                File.Move(source,output);
                try{
                    if(Bin.HashFile(output)!=original)Changed();
                    File.Replace(stage,output,null);
                }catch{
                    if(File.Exists(output) && !File.Exists(source) && Bin.HashFile(output)==original)
                        File.Move(output,source);
                    throw;
                }
            }finally{if(File.Exists(stage))File.Delete(stage);}
        }
    }
}
}
