using helengine.demake.unreal3;
namespace OpeningProbe;
public static class Tests {
    public static int Run(string work) {
        int count=0;void Assert(bool ok,string name){if(!ok)throw new Exception("FAIL "+name);count++;}
        void Reject(Action f,string name){try{f();}catch(InvalidDataException){count++;return;}throw new Exception("FAIL "+name);}
        Reject(()=>Program.SafePath("C:/fixture","../outside"),"parent escape");
        Reject(()=>Program.SafePath("C:/fixture","C:/outside"),"absolute escape");
        Reject(()=>PackageTable.Open("bad.upk",new byte[16]),"unrecognized header");
        var neighbor=new byte[]{0xc1,0x83,0x2a,0x9e,0xe5,2,0x1a,0};
        Reject(()=>PackageTable.Open("neighbor.upk",neighbor),"unverified neighbor version");
        var table=new PackageTable("Synthetic.upk","h",0,"h",new[]{new PackageTable.Import(-1,"Package","Core",0,"Core")},new[]{new PackageTable.Export(1,"World","TheWorld",0,-1,0,0,0,0,0,"a"),new PackageTable.Export(2,"Sequence","MainSequence",1,-1,0,0,0,0,0,"b"),new PackageTable.Export(3,"SeqEvent_LevelLoaded","Start",2,-1,0,0,0,0,0,"c"),new PackageTable.Export(4,"Texture2D","Image",1,-1,0,0,0,0,0,"d")});
        Assert(Program.Nodes(table).Length==3,"only relevant node classes");
        Assert(Program.Nodes(table)[2].Path=="Synthetic.TheWorld.MainSequence.Start","qualified identity");
        Assert(table.ObjectPath(-1)=="Core","import root identity");
        Assert(Program.Nodes(table).Select(n=>n.Id).SequenceEqual(new[]{1,2,3}),"preserve table order without claiming execution order");
        var empty=table with{Exports=Array.Empty<PackageTable.Export>()};Assert(Program.Nodes(empty).Length==0,"no matching nodes is empty");
        if(Directory.Exists(work))throw new InvalidDataException("Tests need a new directory.");
        Directory.CreateDirectory(work);var sample=Path.Combine(work,"synthetic.bin");
        var bytes=Enumerable.Range(0,32).Select(x=>(byte)x).ToArray();File.WriteAllBytes(sample,bytes);
        var row=new Program.Row("synthetic.bin",32,8,PackageTable.Hash(bytes.AsSpan(0,8)),PackageTable.Hash(bytes));
        Assert(Program.Check(work,row,true).Failure==null,"matching full cached hash");
        bytes[31]=99;File.WriteAllBytes(sample,bytes);
        Assert(Program.Check(work,row,false).Failure==null,"prefix check coverage explicitly limited");
        Assert(Program.Check(work,row,true).Failure!=null,"modified bytes beyond prefix rejected");
        bytes[0]=99;File.WriteAllBytes(sample,bytes);Assert(Program.Check(work,row,false).Failure!=null,"modified prefix rejected");
        Assert(Program.Check(work,row with{File="absent.bin"},true).Failure!=null,"missing file is a reading failure");
        var inventory=Path.Combine(work,"unsafe.jsonl");File.WriteAllText(inventory,"{\"file\":\"../escape\"}");
        Reject(()=>Program.Load(inventory),"unsafe inventory rejected");
        var selection=new Program.Selection("synthetic",1,"none",new[]{new Program.Revision(740,26,"LE")});
        Program.RequireRevision(selection,new PackageVersion(740,26,false));Assert(true,"selected exact revision");
        Reject(()=>Program.RequireRevision(selection,new PackageVersion(740,25,false)),"wrong licensee rejected");
        Reject(()=>Program.RequireRevision(selection,new PackageVersion(740,26,true)),"wrong byte order rejected");
        Console.WriteLine($"PASS {count} synthetic assertions");return 0;
    }
}
