using System;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using System.Linq;
using System.Collections.Generic;

namespace SteedBuilder {
internal static class ModuleData {
    internal const int MetaLimit=1024*1024,ProfileLimit=16000000;
    // Validate resource limits before building any XML tree. Metadata is later
    // compared structurally, so a character limit alone cannot bound recursion.
    internal static XDocument Read(byte[] bytes,bool profile){
        int limit=profile?ProfileLimit:MetaLimit;
        Bin.Need(bytes.Length>0 && bytes.Length<=limit);
        var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,
            MaxCharactersInDocument=limit,CloseInput=true};
        int left=profile?650000:60000;
        using(var xml=XmlReader.Create(new MemoryStream(bytes,false),settings)){
            while(xml.Read()){
                left-=1+xml.AttributeCount;
                Bin.Need(left>=0 && xml.AttributeCount<=64 && xml.Depth<=48 && xml.Name.Length<=256);
            }
        }
        using(var xml=XmlReader.Create(new MemoryStream(bytes,false),settings)){
            var doc=XDocument.Load(xml,LoadOptions.PreserveWhitespace);
            Bin.Need(doc.Root!=null && doc.Root.Name=="save");
            return doc;
        }
    }
    static XElement Only(IEnumerable<XElement> list,string id){
        var subset=list.Where(x=>(string)x.Attribute("id")==id).Take(2).ToArray();
        Bin.Need(subset.Length==1);
        return subset[0];
    }
    static XElement Section(XDocument doc,string id){
        var region=Only(doc.Root.Elements("region"),id=="ModuleInfo"?"Config":"ModuleSettings");
        var root=Only(region.Elements("node"),"root");
        var target=Only(root.Elements("children").Elements("node"),id);
        Bin.Need(doc.Descendants("node").Count(n=>(string)n.Attribute("id")==id)==1);
        return target;
    }
    internal static XElement Module(XDocument doc){return Section(doc,"ModuleInfo");}
    internal static string Field(XElement e,string key){
        string value=(string)Only(e.Elements("attribute"),key).Attribute("value");
        Bin.Need(!String.IsNullOrWhiteSpace(value));
        return value;
    }
    internal static Guid Identity(XElement node,string folder){
        Guid uuid;
        Bin.Need(String.Equals(Field(node,"Folder"),folder,StringComparison.OrdinalIgnoreCase));
        Bin.Need(Guid.TryParseExact(Field(node,"UUID"),"D",out uuid) && uuid!=Guid.Empty);
        Bin.Need(String.Equals(folder,"RideProbe",StringComparison.OrdinalIgnoreCase)==(uuid==new Guid(AppCore.ModuleId)));
        return uuid;
    }
    internal static Dictionary<string,Guid> Active(string file,out string stamp){
        LocalFiles.RequireLocal(Path.GetDirectoryName(file));
        byte[] bytes;
        using(var input=LocalFiles.OpenRead(file))bytes=LocalFiles.Contents(input,ProfileLimit);
        stamp=Bin.Hash(bytes);
        var doc=Read(bytes,true);
        var list=Section(doc,"Mods");
        var folders=new Dictionary<string,Guid>(StringComparer.OrdinalIgnoreCase);
        var ids=new HashSet<Guid>();
        foreach(var e in list.Elements("children").Elements("node")){
            Bin.Need((string)e.Attribute("id")=="ModuleShortDesc");
            string f=Field(e,"Folder");
            Bin.Need(f.Length<=255 && !folders.ContainsKey(f));
            var id=Identity(e,f);
            Bin.Need(ids.Add(id));
            folders.Add(f,id);
        }
        Bin.Need(folders.Count>0 && folders.Count==doc.Descendants("node").Count(e=>(string)e.Attribute("id")=="ModuleShortDesc"));
        return folders;
    }
}
}
