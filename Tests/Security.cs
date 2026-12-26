using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
namespace SteedBuilder {
internal static partial class Regression {
    static void Invalid(string label,Action f) {
        bool refused=false;
        try{f();}catch(InvalidDataException){refused=true;}catch(XmlException){refused=true;}
        Check(refused,label);
    }
    static bool Locked(string file){
        try{using(File.Open(file,FileMode.Open,FileAccess.Write,FileShare.ReadWrite|FileShare.Delete))return false;}
        catch(IOException){return true;}
    }
    static void CheckSafety(byte[] a){
        string target=Path.Combine(mods,AppCore.OutputName);
        string backup=other+"backup";
        File.Move(other,backup);
        var missing=Read();
        Check(missing.Count==1 && !missing.CanBuild && missing.Partner==null,"ignore .pakbackup even under legacy Windows wildcard matching");
        File.Move(backup,other);
        string saved=File.ReadAllText(profile);
        File.WriteAllText(profile,saved.Replace(TestId,Guid.NewGuid().ToString()));
        Check(!Read().CanBuild,"folder match alone does not prove activation");
        File.WriteAllText(profile,saved.Replace(TestId,AppCore.ModuleId));
        Check(!Read().CanBuild,"duplicate UUID in active list");
        File.WriteAllText(profile,saved.Replace("id='Mods'","id='Inactive'"));
        Check(!Read().CanBuild,"inactive list cannot enable a module");
        File.WriteAllText(profile,saved);
        string[] bad={ "<save/>",Meta.Replace(TestId,Guid.NewGuid().ToString()),Meta.Replace("Fixture","Other"),
            Meta.Replace(TestId,"not-a-guid"),Meta.Replace("</node>","<attribute id='UUID' value='"+TestId+"'/></node>"),
            Meta.Replace(TestId,AppCore.ModuleId)};
        foreach(string value in bad){
            MakePak(a,71,0,value);
            Check(!Read().CanBuild,"reject incomplete or mismatched module identity "+Array.IndexOf(bad,value));
        }
        Invalid("reject DTD without resolving entities",()=>ModuleData.Read(Encoding.UTF8.GetBytes("<!DOCTYPE save><save/>"),false));
        string nested=String.Concat(Enumerable.Repeat("<n>",55))+String.Concat(Enumerable.Repeat("</n>",55));
        Invalid("limit XML depth",()=>ModuleData.Read(Encoding.UTF8.GetBytes("<save>"+nested+"</save>"),false));
        Invalid("bound metadata before parsing",()=>ModuleData.Read(new byte[ModuleData.MetaLimit+1],false));
        Invalid("bounded reads",()=>LocalFiles.Contents(new MemoryStream(new byte[2]),1));
        Invalid("limit deflate output",()=>Bin.Inflate(new byte[6],Bin.GraphLimit+1));
        Invalid("truncated block-length extension",()=>Bin.Unblock(new byte[]{240,255},5));
        Invalid("oversized literal LZ4 frame",()=>Bin.Frame(new byte[]{4,34,77,24,64,64,192,2,0,0,128,1,2,0,0,0,0},1));
        Invalid("LZ4 extension cannot cross a frame boundary",()=>Bin.Frame(new byte[]{4,34,77,24,64,64,192,1,0,0,0,240,0,0,0,0},15));
        foreach(int length in new[]{1,14,15,270,65536}){
            byte[] literal=new byte[length];
            Check(Bin.Unblock(Bin.Literals(literal),length).SequenceEqual(literal),"literal boundary "+length);
        }
        var header=new byte[40];BitConverter.GetBytes(500L).CopyTo(header,8);header[38]=1;
        byte[] row=new byte[272];Bin.Set(row,256,40);Bin.Set(row,264,100);Bin.Set(row,268,ModuleData.MetaLimit+1);row[263]=2;
        using(var reader=new BinaryReader(new MemoryStream(new byte[500]))){
            Invalid("reject excessive declared metadata before decompression",()=>Pak.ReadGraph(reader,header,row,0,ModuleData.MetaLimit));
            Check(reader.BaseStream.Position==0,"size rejected before payload read");
        }
        MakePak(a,71,0);
        var approved=AppCore.Find(mods,profile,true);
        Check(approved.CanBuild && approved.Output!=null,"verified partner with arbitrary valid UUID");
        MakePak(a,71,0,Meta.Replace("</save>"," </save>"));
        Invalid("metadata changed after confirmation",()=>AppCore.Change(approved));
        MakePak(a,71,0);
        string before=Bin.HashFile(other);
        bool aborted=false;
        try{
            LocalFiles.Commit(approved,delegate{
                var tmp=Directory.GetFiles(mods,"*.tmp").Single();
                Check(Locked(main) && Locked(tmp),"input and stage locked through publication");
                throw new OperationCanceledException();
            });
        }catch(OperationCanceledException){aborted=true;}
        Check(aborted && !File.Exists(target) && Directory.GetFiles(mods,"*.tmp").Length==0 &&
            Bin.HashFile(main)==sourceStamp,"failure after readback preserves original and removes only owned stage");
        bool collision=false;
        try{LocalFiles.Commit(approved,delegate{File.WriteAllText(target,"reserved");});}
        catch(Win32Exception){collision=true;}
        Check(collision && File.ReadAllText(target)=="reserved" && Bin.HashFile(main)==sourceStamp &&
            Directory.GetFiles(mods,"*.tmp").Length==0,"late destination collision never overwrites");
        File.Delete(target);
        using(File.Open(main,FileMode.Open,FileAccess.Read,FileShare.None)){
            Check(!Read().CanBuild,"locked source is not eligible");
        }
        var mode=File.GetAttributes(main);
        try{
            File.SetAttributes(main,mode|FileAttributes.ReadOnly);
            var protectedScan=Read();
            Check(protectedScan.Main.Protected && !protectedScan.CanBuild,"read-only source rejected before confirmation");
        }finally{File.SetAttributes(main,mode);}
        Check(Bin.HashFile(main)==sourceStamp && Bin.HashFile(other)==before && File.ReadAllText(profile)==saved,
            "source, partner and profile intact after failure paths");
        MakePak(a,71,1);
    }
}
}
