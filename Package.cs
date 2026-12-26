using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.IO.Compression;
namespace SteedBuilder {
internal static class Bin {
    internal static void Need(bool yes) { if (!yes) throw new InvalidDataException("Unsupported layout or different release."); }
    internal static int I(byte[] b,int p) { return BitConverter.ToInt32(b,p); }
    internal static int H(byte[] b,int p) { return BitConverter.ToInt16(b,p); }
    internal static void Set(byte[] b,int p,int n) { Buffer.BlockCopy(BitConverter.GetBytes(n),0,b,p,4); }
    internal static void SetH(byte[] b,int p,int n) { Buffer.BlockCopy(BitConverter.GetBytes(checked((short)n)),0,b,p,2); }
    internal static byte[] Part(byte[] b,int p,int n) { Need(p>=0 && n>=0 && n<=b.Length-p);var d=new byte[n];Buffer.BlockCopy(b,p,d,0,n);return d; }
    internal static string Hash(byte[] b) { using (var h=SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-",""); }
    internal static string HashFile(string name) { using (var f=LocalFiles.OpenRead(name)) using(var h=SHA256.Create()) return BitConverter.ToString(h.ComputeHash(f)).Replace("-",""); }
    static int Extra(byte[] b,ref int i,int end,int n) {
        if(n==15) { int x;do { Need(i<end);x=b[i++];n=checked(n+x); } while(x==255); } return n;
    }
    internal const int GraphLimit=24*1024*1024;
    // Decode a single block into an existing history buffer. Linked LSF
    // frames may refer back across the previous block boundary.
    static int Block(byte[] src,int i,int end,byte[] dest,int j,int limit,int history){
        while(i<end){
            int token=src[i++],n=Extra(src,ref i,end,token>>4);
            Need(n<=end-i && n<=limit-j);
            Buffer.BlockCopy(src,i,dest,j,n);i+=n;j+=n;
            if(i==end)break;
            Need(i+2<=end);
            int delta=src[i]+(src[i+1]<<8);i+=2;
            Need(delta>0 && delta<=j-history);
            n=checked(Extra(src,ref i,end,token&15)+4);Need(i<=end && n<=limit-j);
            for(int k=0;k<n;++k){dest[j]=dest[j-delta];++j;}
        }
        return j;
    }
    internal static byte[] Unblock(byte[] src,int length) {
        Need(length>0 && length<96*1024*1024);
        var dest=new byte[length];
        Need(Block(src,0,src.Length,dest,0,length,0)==length);
        return dest;
    }
    internal static byte[] Frame(byte[] input,int length){
        // The game uses the 64 KiB linked frame profile. Also accept the
        // independent block variant. Reject optional fields we cannot verify.
        Need(length>=0 && length<=GraphLimit && input.Length>=11 && I(input,0)==0x184d2204 && input[5]==0x40 &&
            ((input[4]==0x40 && input[6]==0xc0) || (input[4]==0x60 && input[6]==0x82)));
        int i=7,j=0;
        var dest=new byte[length];
        for(;;){
            Need(i<=input.Length-4);
            int word=I(input,i);i+=4;
            if(word==0)break;
            int size=word&0x7fffffff;
            Need(size>0 && size<=65536 && size<=input.Length-i);
            if(word<0){Need(size<=length-j);Buffer.BlockCopy(input,i,dest,j,size);j+=size;}
            else j=Block(input,i,i+size,dest,j,Math.Min(length,j+65536),input[4]==0x60?j:0);
            i+=size;
        }
        Need(j==length && i==input.Length);
        return dest;
    }
    internal static byte[] Inflate(byte[] input,int length){
        Need(length>=0 && length<=GraphLimit && input.Length>=6 && input[0]==120 && (input[1]&32)==0 && (120*256+input[1])%31==0);
        byte[] decoded=new byte[length];
        using(var stream=new MemoryStream(input,2,input.Length-6,false))
        using(var z=new DeflateStream(stream,CompressionMode.Decompress)){
            int done=0;
            while(done<length){int got=z.Read(decoded,done,length-done);Need(got>0);done+=got;}
            Need(z.ReadByte()==-1);
        }
        uint a=1,b=0;
        foreach(byte x in decoded){a=(a+x)%65521;b=(b+a)%65521;}
        int k=input.Length-4;
        Need(input[k]==(byte)(b>>8) && input[k+1]==(byte)b && input[k+2]==(byte)(a>>8) && input[k+3]==(byte)a);
        return decoded;
    }
    internal static byte[] Literals(byte[] src) {
        if(src.Length<15)return new[]{(byte)(src.Length<<4)}.Concat(src).ToArray();
        using(var m=new MemoryStream()) {
            m.WriteByte(240);int remaining=src.Length-15;
            while(remaining>=255){m.WriteByte(255);remaining-=255;}
            m.WriteByte((byte)remaining);m.Write(src,0,src.Length);return m.ToArray();
        }
    }
    internal static byte[] Compress(byte[] src) {
        using(var m=new MemoryStream()) {
            m.WriteByte(120);m.WriteByte(156);
            using(var deflate=new DeflateStream(m,CompressionLevel.Optimal,true)) deflate.Write(src,0,src.Length);
            uint a=1,b=0;
            foreach(byte x in src){a=(a+x)%65521;b=(b+a)%65521;}
            m.WriteByte((byte)(b>>8));m.WriteByte((byte)b);m.WriteByte((byte)(a>>8));m.WriteByte((byte)a);return m.ToArray();
        }
    }
}
internal sealed class Pak {
    internal const string PathKey="Public/Shared/Assets/Blueprints/Characters_Common.lsbc";
    internal const string MetaKey="Mods/RideProbe/meta.lsx";
    internal byte[] Data,Rows,Graph,Meta;
    internal int Priority;
    int at,entry=-1,meta=-1;
    internal static byte[] DirectoryRows(BinaryReader reader,out byte[] header) {
        header=reader.ReadBytes(40);
        Bin.Need(header.Length==40 && Encoding.ASCII.GetString(header,0,4)=="LSPK" && Bin.I(header,4)==18);
        long dir=BitConverter.ToInt64(header,8);
        var stream=reader.BaseStream;
        Bin.Need(dir>=40 && dir<=stream.Length-8);
        stream.Position=dir;
        int count=reader.ReadInt32(),len=reader.ReadInt32();
        Bin.Need(count>0 && count<=350000 && len>0 && len<48000000 && len<=stream.Length-stream.Position);
        Bin.Need(Bin.I(header,16)==len+8);
        byte[] table=reader.ReadBytes(len);Bin.Need(table.Length==len);
        return Bin.Unblock(table,count*272);
    }
    internal static string Key(byte[] rows,int p) {
        int n=0;while(n<256 && rows[p+n]!=0)++n;
        return GraphEncoding.GetString(rows,p,n).Replace('\\','/');
    }
    static readonly Encoding GraphEncoding=new UTF8Encoding(false,true);
    internal static void CheckInputRanges(byte[] rows,int graph,int meta){
        long g=BitConverter.ToInt64(rows,graph+256)&0x0000ffffffffffffL;
        long m=BitConverter.ToInt64(rows,meta+256)&0x0000ffffffffffffL;
        Bin.Need(g+Bin.I(rows,graph+264)<=m || m+Bin.I(rows,meta+264)<=g);
        for(int p=0;p<rows.Length;p+=272) {
            string name=Key(rows,p);
            Bin.Need(name.Length>0 && !name.Contains(":") &&
                name.Split('/').All(x=>x.Length>0 && x!="." && x!=".."));
        }
    }
    internal static byte[] ReadGraph(BinaryReader reader,byte[] h,byte[] rows,int p,int limit=Bin.GraphLimit) {
        Bin.Need(Bin.H(h,38)==1 && h[20]==0 && rows[p+262]==0);
        long off=BitConverter.ToInt64(rows,p+256)&0x0000ffffffffffffL;
        int size=Bin.I(rows,p+264),raw=Bin.I(rows,p+268);
        Bin.Need(off>=40 && size>0 && size<=limit && raw>=0 && raw<=limit && off+size<=BitConverter.ToInt64(h,8));
        reader.BaseStream.Position=off;
        byte[] payload=reader.ReadBytes(size);Bin.Need(payload.Length==size);
        int codec=rows[p+263]&15;
        if(codec==0){Bin.Need(raw==0 || raw==size);return payload;}
        Bin.Need(raw>=64 && raw<=Bin.GraphLimit);
        if(codec==2)return Bin.Unblock(payload,raw);
        if(codec==1)return Bin.Inflate(payload,raw);
        throw new InvalidDataException();
    }
    // These boundaries are used only by the writer. The selected stream
    // must own its aligned range. Other assets may share their own offsets.
    internal static void CheckLayout(BinaryReader reader,byte[] h,byte[] rows,int graph,int meta) {
        long dir=BitConverter.ToInt64(h,8);
        Bin.Need(graph>=0 && meta>=0 && graph!=meta && h[20]==0 && Bin.H(h,38)==1 && h.Skip(22).Take(16).All(x=>x==0));
        Bin.Need(dir+Bin.I(h,16)==reader.BaseStream.Length);
        reader.BaseStream.Position=dir+4;
        Bin.Need(reader.ReadInt32()==Bin.I(h,16)-8);
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long start=Bin.I(rows,graph+256),size=Bin.I(rows,graph+264);
        long end=(start+size-40+63)/64*64+40;
        Bin.Need(start>=40 && (start-40)%64==0 && size>0 && end<=dir);
        long mstart=Bin.I(rows,meta+256),msize=Bin.I(rows,meta+264);
        long mend=(mstart+msize-40+63)/64*64+40;
        Bin.Need(mstart>=40 && (mstart-40)%64==0 && msize>0 && mend<=dir);
        for(int i=0;i<rows.Length;i+=272) {
            string key=Key(rows,i);
            Bin.Need(key.Length>0 && names.Add(key) && key.Split('/').All(x=>x!="" && x!="." && x!=".."));
            long off=Bin.I(rows,i+256),len=Bin.I(rows,i+264);
            Bin.Need(Bin.H(rows,i+260)==0 && rows[i+262]==0 && off>=40 && len>=0 && off+len<=dir);
            if(i!=graph)Bin.Need(off+len<=start || off>=end);
            if(i!=meta)Bin.Need(off+len<=mstart || off>=mend);
        }
    }
    // Only the main PAK and the new staged file need their entire payload in memory.
    internal Pak(string file) {
        using(var f=LocalFiles.OpenRead(file))Load(f);
    }
    internal Pak(Stream file){Load(file);}
    void Load(Stream file) {
        Bin.Need(file.Length>10000);
        Data=LocalFiles.Contents(file,256*1024*1024-1);
        using(var reader=new BinaryReader(new MemoryStream(Data,false))) {
            byte[] h;Rows=DirectoryRows(reader,out h);
            Priority=h[21];at=checked((int)BitConverter.ToInt64(h,8));
            for(int p=0;p<Rows.Length;p+=272){
                string key=Key(Rows,p);
                if(key==PathKey){Bin.Need(entry<0);entry=p;}
                if(key==MetaKey){Bin.Need(meta<0);meta=p;}
            }
            CheckLayout(reader,h,Rows,entry,meta);
            Graph=ReadGraph(reader,h,Rows,entry);Meta=ReadGraph(reader,h,Rows,meta,1024*1024);
        }
    }
    // Keep physical stream sharing intact. Only the graph and the module
    // description receive new payloads. Directory offsets use the new sizes.
    internal void Save(FileStream stream,byte[] replacement,int priority,string expected) {
        Bin.Need(stream.Length==0 && stream.Position==0 && replacement.Length<=Bin.GraphLimit);
        Bin.Need(Bin.Hash(Data)==expected && priority>=0 && priority<=255);
        byte[] label=AppCore.Label(Meta);
        byte[] rows=(byte[])Rows.Clone();
        int[] edits=new[]{entry,meta}.OrderBy(x=>Bin.I(Rows,x+256)).ToArray();
        int[] ends=new int[2],delta=new int[2];
        using(var wr=new BinaryWriter(stream,Encoding.UTF8,true)) {
            int cursor=0;
            for(int k=0;k<edits.Length;k++){
                int p=edits[k],offset=Bin.I(Rows,p+256),size=Bin.I(Rows,p+264);
                byte[] content=p==entry?replacement:label;
                byte[] compressed=Bin.Compress(content);
                wr.Write(Data,cursor,offset-cursor);
                Bin.Set(rows,p+256,checked((int)stream.Position));
                rows[p+263]=65;Bin.Set(rows,p+264,compressed.Length);Bin.Set(rows,p+268,content.Length);
                wr.Write(compressed);
                while((stream.Position-40)%64!=0)wr.Write((byte)173);
                cursor=(offset+size-40+63)/64*64+40;
                ends[k]=cursor;delta[k]=checked((int)stream.Position-cursor);
            }
            wr.Write(Data,cursor,at-cursor);
            for(int p=0;p<rows.Length;p+=272) {
                if(p==entry || p==meta)continue;
                int off=Bin.I(Rows,p+256);
                int move=off>=ends[1]?delta[1]:off>=ends[0]?delta[0]:0;
                Bin.Set(rows,p+256,checked(off+move));
            }
            long dir=stream.Position;
            var packed=Bin.Literals(rows);
            wr.Write(rows.Length/272);wr.Write(packed.Length);wr.Write(packed);
            stream.Position=8;wr.Write(dir);wr.Write(packed.Length+8);
            stream.Position=21;wr.Write((byte)priority);
        }
        stream.Flush(true);
        var reread=new Pak(stream);
        for(int i=0;i<40;i++)if((i<8 || i>=20) && i!=21)Bin.Need(Data[i]==reread.Data[i]);
        Bin.Need(reread.Priority==priority && reread.Graph.SequenceEqual(replacement)
            && reread.Meta.SequenceEqual(label) && reread.Rows.SequenceEqual(rows));
        // Compare unchanged physical ranges once, including any duplicate offsets.
        int begin=40;
        for(int k=0;k<=edits.Length;k++){
            int end=k==edits.Length?at:Bin.I(Rows,edits[k]+256);
            int offset=k==0?0:delta[k-1];
            for(int i=begin;i<end;i++)if(Data[i]!=reread.Data[i+offset])throw new InvalidDataException("Readback mismatch.");
            if(k<edits.Length)begin=ends[k];
        }
    }
}
}
