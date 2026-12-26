using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;

namespace SteedBuilder {
internal static class NativeLayout {
    // Structural reference for the unchanged game portion only. Ignore build
    // identity, physical layout, compression and dictionary ordering.
    static void Encode(BinaryWriter w,Node n,bool root) {
        w.Write(n.Name);w.Write(n.Key??"");w.Write(n.Fields.Count);
        foreach(var f in n.Fields) {
            w.Write(f.Name);w.Write(f.Type);w.Write(f.Value.Length);
            if(!root || f.Name!="BuildID")w.Write(f.Value);
        }
        w.Write(n.Kids.Count);
        foreach(var child in n.Kids)Encode(w,child,false);
    }
    internal static string Signature(Node root){
        using(var sha=SHA256.Create())
        using(var hashing=new CryptoStream(Stream.Null,sha,CryptoStreamMode.Write))
        using(var buffer=new BufferedStream(hashing,65536))
        using(var w=new BinaryWriter(buffer,Encoding.UTF8,true)){
            Encode(w,root,true);w.Flush();hashing.FlushFinalBlock();
            return BitConverter.ToString(sha.Hash).Replace("-","");
        }
    }
}
}
