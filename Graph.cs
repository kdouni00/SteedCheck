using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SteedBuilder {
internal sealed class Field {
    internal string Name;
    internal int Type;
    internal byte[] Value;
    internal int Num {
        get { Bin.Need(Type==2 && Value.Length==2); return Bin.H(Value,0); }
        set { Bin.Need(Type==2 && Value.Length==2); Bin.SetH(Value,0,value); }
    }
    internal string Text { get {
        Bin.Need((Type==22 || Type==23) && Value.Length>0 && Value[Value.Length-1]==0);
        string s=Graph.Utf8.GetString(Value,0,Value.Length-1);
        Bin.Need(s.IndexOf('\0')<0);
        return s;
    } }
    internal bool Same(Field b) { return b!=null && Name==b.Name && Type==b.Type && Value.SequenceEqual(b.Value); }
}
internal sealed class Node {
    internal string Name,Key;
    internal List<Field> Fields=new List<Field>();
    internal List<Node> Kids=new List<Node>();
    internal Field Get(string name){return Fields.Find(a=>a.Name==name);}
    internal Field this[string key] { get {var f=Get(key);Bin.Need(f!=null);return f;} }
    internal IEnumerable<Node> Group(string group) {return Kids.Where(n=>n.Name==group);}
    internal IEnumerable<Field> All() {
        foreach(var f in Fields)yield return f;
        foreach(var c in Kids)foreach(var f in c.All())yield return f;
    }
    internal List<int> Args(){return All().Where(f=>f.Name=="Object").Select(f=>f.Num).ToList();}
    internal bool Same(Node b) {
        if(b==null || Name!=b.Name || Key!=b.Key || Fields.Count!=b.Fields.Count || Kids.Count!=b.Kids.Count)return false;
        for(int i=0;i<Fields.Count;i++)if(!Fields[i].Same(b.Fields[i]))return false;
        for(int i=0;i<Kids.Count;i++)if(!Kids[i].Same(b.Kids[i]))return false;
        return true;
    }
    internal Node Copy() {
        var n=new Node{Name=Name,Key=Key};
        foreach(var f in Fields)n.Fields.Add(new Field{Name=f.Name,Type=f.Type,Value=(byte[])f.Value.Clone()});
        foreach(var c in Kids)n.Kids.Add(c.Copy());
        return n;
    }
}
internal sealed class Graph {
    internal static readonly Encoding Utf8=new UTF8Encoding(false,true);
    internal Node Root;
    byte[] header;
    readonly Dictionary<string,int> names=new Dictionary<string,int>();
    // LSF 7 with sibling indices and key table. Normalize the original four
    // data streams and the name table before interpreting any record offsets.
    static byte[] Expand(byte[] b) {
        Bin.Need(b.Length>=64 && b.Length<=Bin.GraphLimit && Encoding.ASCII.GetString(b,0,4)=="LSOF"
            && Bin.I(b,4)==7 && Bin.I(b,60)==1);
        int codec=Bin.I(b,56)&15;
        var sizes=new int[]{16,32,40,48,24};
        int total=64,packed=64;
        foreach(int p in sizes) {
            int n=Bin.I(b,p),len=Bin.I(b,p+4);
            Bin.Need(n>=0 && n<=Bin.GraphLimit-total && len>=0);
            total+=n;packed=checked(packed+(len==0?n:len));
        }
        Bin.Need(b.Length==packed);
        if(codec==0){Bin.Need(total==packed && sizes.All(p=>Bin.I(b,p+4)==0 || Bin.I(b,p+4)==Bin.I(b,p)));return b;}
        Bin.Need(codec==1 || codec==2);
        byte[] output=new byte[total];
        Buffer.BlockCopy(b,0,output,0,64);
        int from=64,to=64;
        foreach(int p in sizes){
            int n=Bin.I(b,p),len=Bin.I(b,p+4);
            if(len==0)Buffer.BlockCopy(b,from,output,to,n);
            else {
                byte[] input=Bin.Part(b,from,len);
                byte[] data=codec==1?Bin.Inflate(input,n):(p==16?Bin.Unblock(input,n):Bin.Frame(input,n));
                Buffer.BlockCopy(data,0,output,to,n);
            }
            Bin.Set(output,p+4,0);from+=len==0?n:len;to+=n;
        }
        Bin.Set(output,56,0);
        return output;
    }
    // Repeated references to a few long table strings must not amplify into
    // unbounded work when the graph is normalized.
    int remainingNames=16*1024*1024;
    string Lookup(Dictionary<int,string> ids,int key){
        string s;
        Bin.Need(ids.TryGetValue(key,out s));
        remainingNames-=s.Length;
        Bin.Need(remainingNames>=0);
        return s;
    }
    internal Graph(byte[] file) {
        byte[] b=Expand(file);
        int np=64+Bin.I(b,16),ap=np+Bin.I(b,32),vp=ap+Bin.I(b,40),kp=vp+Bin.I(b,48);
        Bin.Need(np>=68 && np<=1048576 && ap>np && (ap-np)%16==0 && (vp-ap)%16==0 && (b.Length-kp)%8==0);
        Bin.Need((ap-np)/16<=240000 && (vp-ap)/16<=560000);
        header=Bin.Part(b,0,np);
        var ids=new Dictionary<int,string>();
        int i=68,buckets=Bin.I(b,64);
        Bin.Need(buckets>0 && buckets<=32768);
        for(int h=0;h<buckets;h++) {
            Bin.Need(i+2<=np);int n=Bin.H(b,i);i+=2;Bin.Need(n>=0);
            for(int j=0;j<n;j++){
                Bin.Need(i+2<=np);int size=Bin.H(b,i);i+=2;
                Bin.Need(size>0 && size<=1024 && size<=np-i);
                string text=Utf8.GetString(b,i,size);i+=size;
                Bin.Need(text.IndexOf('\0')<0);
                ids.Add(h<<16|j,text);names.Add(text,h<<16|j);
            }
        }
        Bin.Need(i==np);
        int count=(ap-np)/16,attrCount=(vp-ap)/16,attr=0,pos=0;
        // The engine may append attributes long after creating a node.
        // Verify the entire value area once, then follow each link at most once.
        var visited=new bool[attrCount];
        for(int p=ap;p<vp;p+=16) {
            int len=Bin.I(b,p+4)>>6;
            Bin.Need(len>=0 && len<=kp-vp-pos && Bin.I(b,p+12)==pos);
            pos+=len;
        }
        Bin.Need(pos==kp-vp);
        var nodes=new List<Node>(count);
        int[] last=Enumerable.Repeat(-1,count).ToArray();
        var path=new Stack<int>();
        for(int idx=0;idx<count;idx++){
            i=np+idx*16;
            var obj=new Node {Name=Lookup(ids,Bin.I(b,i))};
            int parent=Bin.I(b,i+4);
            if(idx==0){Bin.Need(parent==-1 && obj.Name=="Genome");Root=obj;}
            else {
                Bin.Need(parent>=0 && parent<idx);
                while(path.Count>0 && path.Peek()!=parent)path.Pop();
                Bin.Need(path.Count>0 && path.Count<80);
                int prev=last[parent];
                if(prev>=0)Bin.Need(Bin.I(b,np+prev*16+8)==idx);
                last[parent]=idx;
                nodes[parent].Kids.Add(obj);
            }
            path.Push(idx);nodes.Add(obj);
            int sibling=Bin.I(b,i+8);
            Bin.Need(sibling==-1 || (idx>0 && sibling>idx && sibling<count && Bin.I(b,np+sibling*16+4)==parent));
            HashSet<string> seenNames=null;
            for(int a=Bin.I(b,i+12);a!=-1;){
                Bin.Need(a>=0 && a<attrCount && !visited[a] && obj.Fields.Count<1024);
                visited[a]=true;attr++;
                int p=ap+16*a,lenType=Bin.I(b,p+4),len=lenType>>6;
                var name=Lookup(ids,Bin.I(b,p));
                if(obj.Fields.Count==16)seenNames=new HashSet<string>(obj.Fields.Select(x=>x.Name),StringComparer.Ordinal);
                Bin.Need(seenNames!=null?seenNames.Add(name):obj.Get(name)==null);
                obj.Fields.Add(new Field{Name=name,Type=lenType&63,Value=Bin.Part(b,vp+Bin.I(b,p+12),len)});
                a=Bin.I(b,p+8);
            }
        }
        Bin.Need(attr==attrCount && pos==kp-vp);
        for(i=kp;i<b.Length;i+=8) {
            int index=Bin.I(b,i);Bin.Need(index>=0 && index<count);
            var node=nodes[index];Bin.Need(node.Key==null);node.Key=Lookup(ids,Bin.I(b,i+4));
        }
    }
    BinaryWriter nw,aw,vw,kw;
    static BinaryWriter Writer(){return new BinaryWriter(new MemoryStream());}
    void Emit(Node n,int parent,bool sibling) {
        int index=checked((int)nw.BaseStream.Position)/16;
        nw.Write(names[n.Name]);nw.Write(parent);nw.Write(-1);nw.Write(n.Fields.Count==0?-1:(int)aw.BaseStream.Position/16);
        if(n.Key!=null){kw.Write(index);kw.Write(names[n.Key]);}
        for(int i=0;i<n.Fields.Count;++i) {
            Field a=n.Fields[i];int j=(int)aw.BaseStream.Position/16;
            aw.Write(names[a.Name]);aw.Write((a.Value.Length<<6)|a.Type);
            aw.Write(i+1<n.Fields.Count?j+1:-1);aw.Write((int)vw.BaseStream.Position);vw.Write(a.Value);
        }
        for(int i=0;i<n.Kids.Count;++i)Emit(n.Kids[i],index,i+1<n.Kids.Count);
        if(sibling) {
            long end=nw.BaseStream.Position;nw.BaseStream.Position=index*16+8;
            nw.Write((int)end/16);nw.BaseStream.Position=end;
        }
    }
    internal byte[] Serialize() {
        using(nw=Writer())using(aw=Writer())using(vw=Writer())using(kw=Writer()){
            Emit(Root,-1,false);
            long total=header.Length+nw.BaseStream.Length+aw.BaseStream.Length+vw.BaseStream.Length+kw.BaseStream.Length;
            Bin.Need(total<=Bin.GraphLimit);
            Bin.Set(header,24,(int)kw.BaseStream.Length);Bin.Set(header,32,(int)nw.BaseStream.Length);
            Bin.Set(header,40,(int)aw.BaseStream.Length);Bin.Set(header,48,(int)vw.BaseStream.Length);
            byte[] result=new byte[(int)total];
            using(var output=new MemoryStream(result,true)){
                output.Write(header,0,header.Length);
                foreach(var part in new[]{nw,aw,vw,kw})((MemoryStream)part.BaseStream).WriteTo(output);
            }
            return result;
        }
    }
}
}
