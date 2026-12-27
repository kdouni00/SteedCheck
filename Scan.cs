using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
namespace SteedBuilder {
internal class Item {
    internal string Path,Name,Module,Note,PackageStamp,DirectoryStamp,MetadataStamp;
    internal Guid ModuleId;
    internal bool? Enabled;
    internal bool IsSteed,Marked,Unreadable,Protected;
    internal int Priority;
}
internal class Scan {
    internal string Folder,Profile;
    internal int Count;
    internal List<Item> Items=new List<Item>();
    internal Item Main,Partner; internal bool CanBuild,Installed; internal string Title,Message;
    internal string InputStamp,OutputStamp,ProfileStamp;
    internal int Priority;
    internal byte[] Output;
    // Both 254 and 255 yield priority 255. Only an actual tie needs a warning.
    internal bool PriorityTie { get { return Partner!=null && Partner.Priority==byte.MaxValue; } }
    internal string Report(){
        return Title+Environment.NewLine+Message+Environment.NewLine+
            (CanBuild ? AppCore.T("将生成  ","Output  ")+AppCore.OutputName+Environment.NewLine : "")+Folder+Environment.NewLine+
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
    internal static readonly string Folder=String.IsNullOrWhiteSpace(Local)?"":System.IO.Path.Combine(Local,"Larian Studios","Baldur's Gate 3","Mods");
    internal static Scan ScanInstalled(){
        Bin.Need(!String.IsNullOrEmpty(Folder));
        return Find(Folder,Path.Combine(Folder,"..","PlayerProfiles","Public","modsettings.lsx"));
    }
    static XDocument CheckModule(byte[] content,out XElement title){
        var doc=ModuleData.Read(content,false);
        var module=ModuleData.Module(doc);
        Bin.Need(ModuleData.Identity(module,"RideProbe")==new Guid(ModuleId));
        Bin.Need(ModuleData.Field(module,"Folder")=="RideProbe");
        long version;
        Bin.Need(Int64.TryParse(ModuleData.Field(module,"Version64"),out version) && version>0);
        Bin.Need(ModuleData.Field(module,"Name").Length<=512);
        title=module.Elements("attribute").Single(x=>(string)x.Attribute("id")=="Name");
        return doc;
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
    internal static string State(Item i) {
        if(i.Unreadable)return T("读取失败","Unreadable");
        if(!i.Enabled.HasValue)return T("未知","Unknown");
        return i.Enabled.Value?T("已启用","Enabled"):T("未启用","Disabled");
    }
    // Read module identity here. Decode graphs only after ruling out
    // disabled modules, multiple active overrides and ambiguous packages.
    static Item Inspect(string path,Dictionary<string,Guid> active) {
        var item=new Item{Path=path,Name=Path.GetFileName(path)};
        try {
            var mods=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int hits=0,graph=-1,meta=-1;
            Bin.Need(!item.Name.Any(c=>Char.IsControl(c) || Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format));
            using(var f=LocalFiles.OpenRead(path))using(var r=new BinaryReader(f)) {
                byte[] h;byte[] rows=Pak.DirectoryRows(r,out h);
                item.Priority=h[21];
                for(int p=0;p<rows.Length;p+=272) {
                    if((rows[p]|32)!='m' && (rows[p]|32)!='p')continue;
                    string key=Pak.Key(rows,p);
                    if(String.Equals(key,Pak.PathKey,StringComparison.OrdinalIgnoreCase)){++hits;graph=p;}
                    if(key.StartsWith("Mods/",StringComparison.OrdinalIgnoreCase)&&key.EndsWith("/meta.lsx",StringComparison.OrdinalIgnoreCase)) {
                        var parts=key.Split('/');
                        if(parts.Length==3){
                            Bin.Need(!String.IsNullOrWhiteSpace(parts[1]) && mods.Add(parts[1]));
                            meta=p;
                        }
                    }
                }
                if(hits==0)return null;
                Bin.Need(hits==1 && mods.Count==1 && meta>=0);
                item.Module=mods.Single();
                byte[] data=Pak.ReadGraph(r,h,rows,meta,ModuleData.MetaLimit);
                item.ModuleId=ModuleData.Identity(ModuleData.Module(ModuleData.Read(data,false)),item.Module);
                item.MetadataStamp=Bin.Hash(data);
                item.DirectoryStamp=Bin.Hash(rows);
                if(active!=null){
                    Guid id;
                    bool enabled=active.TryGetValue(item.Module,out id);
                    Bin.Need(enabled?id==item.ModuleId:!active.ContainsValue(item.ModuleId));
                    item.Enabled=enabled;
                }
                item.IsSteed=mods.Contains("RideProbe");
                if(item.IsSteed) {
                    item.Protected=!LocalFiles.SingleWritableName(f.SafeFileHandle);
                    Bin.Need(f.Length<256*1024*1024 && Pak.Key(rows,meta)==Pak.MetaKey && Pak.Key(rows,graph)==Pak.PathKey);
                    Pak.CheckLayout(r,h,rows,graph,meta);
                    XElement title;
                    CheckModule(data,out title);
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
            return item;
        }catch(Exception){
            item.Unreadable=true;item.Note=T("包目录、路径或模块身份异常","Invalid archive, path or module identity");return item;
        }
    }
    static byte[] ReadInput(BinaryReader reader,Item item) {
        byte[] h;byte[] rows=Pak.DirectoryRows(reader,out h);
        Bin.Need(h[21]==item.Priority && Bin.Hash(rows)==item.DirectoryStamp);
        int entry=-1,meta=-1;
        string metaPath="Mods/"+item.Module+"/meta.lsx";
        for(int p=0;p<rows.Length;p+=272) {
            string key=Pak.Key(rows,p);
            if(String.Equals(key,Pak.PathKey,StringComparison.OrdinalIgnoreCase)){Bin.Need(entry==-1);entry=p;}
            if(String.Equals(key,metaPath,StringComparison.OrdinalIgnoreCase)){Bin.Need(meta==-1);meta=p;}
        }
        Bin.Need(entry>=0 && meta>=0 && Bin.Hash(Pak.ReadGraph(reader,h,rows,meta,ModuleData.MetaLimit))==item.MetadataStamp);
        Pak.CheckInputRanges(rows,entry,meta);
        return Pak.ReadGraph(reader,h,rows,entry);
    }
    static void Plan(Scan s,bool retain) {
        try {
            s.Priority=Compatibility.Priority(s.Partner.Priority);
            byte[] candidate;
            using(var f=new BinaryReader(LocalFiles.OpenRead(s.Partner.Path)))candidate=ReadInput(f,s.Partner);
            var main=new Pak(s.Main.Path);
            Bin.Need(Bin.Hash(main.Data)==s.Main.PackageStamp);
            byte[] graph=Compatibility.Merge(main.Graph,candidate);
            // Computed per scan, never compared against a list of allowed files.
            s.InputStamp=Bin.Hash(candidate);
            s.OutputStamp=Bin.Hash(graph);
            if(retain)s.Output=graph;
            s.Partner.Note=T("结构检查通过","Structure verified");
            s.CanBuild=true;
            if(s.PriorityTie){
                s.Partner.Note=T("结构通过 · 优先级 255（上限）","Verified · priority 255 (max)");
                s.Title=T("另一个模组已使用最高包优先级（255）","Another mod uses the maximum package priority (255)");
                s.Message=T("兼容包也将使用 255。游戏可能仍会加载另一份蓝图，合并后请在游戏中验证动画。\n合并不可逆，主包不会备份。",
                    "The merged package will also use 255. BG3 may still load the other blueprint. Check both mods in game.\nIrreversible. No backup is kept.");
                return;
            }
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
        Bin.Need(!String.IsNullOrWhiteSpace(folder) && !String.IsNullOrWhiteSpace(profile));
        var s=new Scan{Folder=Path.GetFullPath(folder),Profile=Path.GetFullPath(profile)};
        if(!Directory.Exists(folder)) {
            s.Title=T("没有找到 Mods 文件夹","Mods folder not found");s.Message=T("请检查游戏的 Mods 文件夹。","Check your game's Mods folder.");return s;
        }
        LocalFiles.RequireLocal(s.Folder);
        Dictionary<string,Guid> active=null;
        try {active=ModuleData.Active(s.Profile,out s.ProfileStamp);}catch(Exception){}
        foreach(var file in Directory.EnumerateFiles(s.Folder,"*.pak",SearchOption.TopDirectoryOnly)
            .Where(f=>String.Equals(Path.GetExtension(f),".pak",StringComparison.OrdinalIgnoreCase))) {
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
            s.Installed=true;
            s.Title=T("已安装兼容版","Compatible Version installed");
            if(s.PriorityTie && s.Main.Priority==byte.MaxValue && s.Main.Name==OutputName)
                s.Message=T("若骑姿仍然缺失，在兼容包文件名前加几个 “!” (ASCII 33) 或许有帮助。",
                    "Adding a few “!” (ASCII 33) characters to the start of the merged filename may help.");
            else
                s.Message=T("不能重复合并。更换输入或恢复原版时，请移除兼容版，从 Nexus Mods 重新安装主包。",
                    "Cannot merge twice. For a new merge or the original, remove the Compatible Version and reinstall Find Steed from Nexus Mods.");
        }else if(s.Main.Protected) {
            s.Title=T("主包受保护","Protected main package");
            s.Message=T("主包只读或有多个硬链接，无法直接替换。","The main package is read-only or has multiple hard links. It cannot be replaced.");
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
            s.Partner.Path!=shown.Partner.Path || s.Partner.DirectoryStamp!=shown.Partner.DirectoryStamp ||
            s.Partner.MetadataStamp!=shown.Partner.MetadataStamp || s.InputStamp!=shown.InputStamp || s.OutputStamp!=shown.OutputStamp ||
            s.Partner.Priority!=shown.Partner.Priority ||
            s.Priority!=shown.Priority || s.ProfileStamp!=shown.ProfileStamp)Changed();
        using(var folder=LocalFiles.LockDirectory(s.Folder))
        using(var profile=LocalFiles.OpenRead(s.Profile))
        using(var partner=new BinaryReader(LocalFiles.OpenRead(s.Partner.Path))){
            if(Bin.Hash(LocalFiles.Contents(profile,ModuleData.ProfileLimit))!=s.ProfileStamp ||
                Bin.Hash(ReadInput(partner,s.Partner))!=s.InputStamp)Changed();
            LocalFiles.Commit(s,CheckIdle);
        }
    }
}
}
