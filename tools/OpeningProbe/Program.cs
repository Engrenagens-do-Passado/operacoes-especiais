using System.Text.Json;
using System.Text.RegularExpressions;
using helengine.demake.unreal3;

namespace OpeningProbe;
public static class Program {
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public static int Main(string[] args) {
        try {
            if(args.Length==2 && args[0]=="self-test") return Tests.Run(args[1]);
            if(args.Length==2 && args[0]=="summary") {
                using var doc=JsonDocument.Parse(File.ReadAllText(args[1]));var r=doc.RootElement;
                if(r.TryGetProperty("nodes",out var n)) {
                    var p=r.GetProperty("properties").EnumerateArray().ToArray();
                    Console.WriteLine($"{r.GetProperty("file").GetString()} version={r.GetProperty("version").GetString()} exports={r.GetProperty("exports")} nodes={n.GetArrayLength()} dependencies={r.GetProperty("dependencies").GetArrayLength()} properties-read={p.Count(x=>x.GetProperty("status").GetString()=="read")} failed={p.Count(x=>x.GetProperty("status").GetString()=="failed")}");
                    foreach(var g in n.EnumerateArray().GroupBy(x=>x.GetProperty("kind").GetString()).OrderByDescending(g=>g.Count()).Take(12)) Console.WriteLine($"{g.Key}={g.Count()}");
                    var names=p.Where(x=>x.GetProperty("status").GetString()=="read").SelectMany(x=>x.GetProperty("properties").EnumerateArray().Select(f=>new {id=x.GetProperty("id").GetInt32(),field=f})).Where(x=>x.field.GetProperty("name").GetString() is "PackageName" or "EventName").ToArray();
                    Console.WriteLine($"package/event name properties={names.Length}");
                    foreach(var x in names.Take(24)) {var v=x.field.GetProperty("value");Console.WriteLine($"id={x.id} {x.field.GetProperty("name")}={(v.ValueKind==JsonValueKind.Object&&v.TryGetProperty("text",out var t)?t.GetString():v.GetRawText())}");}
                    Console.WriteLine($"opaque OutputLinks={p.Where(x=>x.GetProperty("status").GetString()=="read").Sum(x=>x.GetProperty("properties").EnumerateArray().Count(f=>f.GetProperty("name").GetString()=="OutputLinks"&&f.GetProperty("opaque").GetBoolean()))}");
                    var connections=p.Where(x=>x.TryGetProperty("connections",out var c)&&c.ValueKind==JsonValueKind.Object).Select(x=>x.GetProperty("connections")).ToArray();
                    var valid=connections.Where(x=>x.GetProperty("status").GetString()=="read").ToArray();
                    var outputs=valid.Where(x=>x.GetProperty("outputLinks").ValueKind==JsonValueKind.Array).SelectMany(x=>x.GetProperty("outputLinks").EnumerateArray()).ToArray();
                    Console.WriteLine($"connection-objects-read={valid.Length} failed={connections.Length-valid.Length} output-pins={outputs.Length} wires={outputs.Sum(x=>x.GetProperty("links").ValueKind==JsonValueKind.Array?x.GetProperty("links").GetArrayLength():0)}");
                } else Console.WriteLine($"selected={r.GetProperty("selected").GetArrayLength()} failures={r.GetProperty("selected").EnumerateArray().Count(x=>x.GetProperty("failure").ValueKind!=JsonValueKind.Null)}");
                return 0;
            }
            if(args.Length<1) throw new ArgumentException("OpeningProbe inventory|package --root PATH --inventory JSONL --match REGEX --output NEW_JSON [--file RELATIVE_PACKAGE] [--property-start N]");
            var opt=new Dictionary<string,string>();
            for(int i=1;i<args.Length;i+=2) { if(i+1==args.Length||!args[i].StartsWith("--")||!opt.TryAdd(args[i][2..],args[i+1]))throw new ArgumentException("Invalid or duplicate option."); }
            string Get(string key)=>opt.TryGetValue(key,out var v)?v:throw new ArgumentException("Missing --"+key);
            string root=Path.GetFullPath(Get("root")), inventory=Get("inventory"), output=Get("output");
            var profile=opt.TryGetValue("profile",out var profilePath)?JsonSerializer.Deserialize<Selection>(File.ReadAllText(profilePath),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new InvalidDataException("Empty profile."):null;
            var rows=Load(inventory); object report; int code;
            if(args[0]=="inventory") {
                string criterion=opt.TryGetValue("match",out var match)?match:profile?.CandidatePattern??throw new ArgumentException("Missing --match or --profile.");
                var regex=new Regex(criterion,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(2));
                var selected=rows.Where(r=>regex.IsMatch(r.File)).ToArray();
                var checks=selected.Select(r=>Check(root,r,false)).ToArray();
                report=new {schema=1,kind="filename-candidates",inventorySha256=PackageFiles.Digest(inventory),root,profile,criterion,total=rows.Length,selected=checks,limits=new[]{"A file name is a candidate, not proof of campaign order.","Prefix validation does not validate all package bytes; use package mode for full SHA-256.","No runtime, timing, ten-minute boundary, conversion or boot evidence."}};
                code=checks.Any(c=>c.Failure!=null)?2:selected.Length==0?3:0;
            } else if(args[0]=="package") {
                var file=Get("file"); var row=rows.SingleOrDefault(r=>r.File==file)??throw new InvalidDataException("Package absent from inventory.");
                var check=Check(root,row,true); if(check.Failure!=null)throw new InvalidDataException(check.Failure);
                var bytes=PackageFiles.Read(SafePath(root,file));
                if(PackageTable.Hash(bytes)!=check.Sha256)throw new InvalidDataException("Source changed between validation and read.");
                var version=PackageVersion.Read(bytes); if(profile!=null)RequireRevision(profile,version); var table=PackageTable.Open(file,bytes);
                var nodes=Nodes(table); var deps=table.Imports.Where(i=>i.Parent==0).Select(i=>new {i.Id,i.Name,i.Kind,i.ClassPackage,path=table.ObjectPath(i.Id)}).ToArray();
                object[] properties=Array.Empty<object>();
                if(opt.TryGetValue("property-start",out var offset)) {
                    var pp=new PropertyPackage(file,bytes); int start=int.Parse(offset);
                    properties=nodes.Where(n=>n.Kind is not ("World" or "Level")).Select(n=>ReadProperties(pp,n.Id,start,opt.GetValueOrDefault("connections")=="true")).ToArray();
                }
                report=new {schema=1,kind="static-package-evidence",file,profile,inventorySha256=PackageFiles.Digest(inventory),version=version.ToString(),check,packageSha256=table.Sha256,expandedSha256=table.ExpandedSha256,exports=table.Exports.Length,imports=table.Imports.Length,nodes,dependencies=deps,properties,limits=new[]{"Import roots are static dependencies, not proof of residency or load order.","Sequence nodes are enumerated, never sorted into a claimed execution order.","Generic arrays remain opaque; optional connections use only the shared verified OutputLinks decoder.","Serialized links and pin indices do not establish runtime activation, complete conditions, timing or cross-package event dispatch.","Property prefix is an explicit caller hypothesis; failures are preserved per object.","No gameplay, timing, resource conversion, target image or ten-minute completeness is claimed."}};
                code=2;
            } else throw new ArgumentException("Unknown command.");
            using(var stream=new FileStream(output,FileMode.CreateNew))JsonSerializer.Serialize(stream,report,Json);
            Console.WriteLine($"{args[0]} rows={rows.Length} report={Path.GetFullPath(output)} exit={code}");return code;
        } catch(Exception ex) {Console.Error.WriteLine(ex.GetType().Name+": "+ex.Message);return 1;}
    }
    public sealed record Row(string File,long Bytes,int PrefixBytes,string PrefixSha256,string? FullSha256);
    public sealed record Revision(ushort Version,ushort Licensee,string ByteOrder);
    public sealed record Selection(string TargetId,int SteamAppId,string CandidatePattern,Revision[] ExpectedRevisions);
    public static void RequireRevision(Selection profile,PackageVersion v) {
        if(!profile.ExpectedRevisions.Any(x=>x.Version==v.Version&&x.Licensee==v.Licensee&&x.ByteOrder==v.ByteOrder))throw new InvalidDataException("Variant outside selected profile: "+v);
    }
    public sealed record Validation(string File,long Bytes,string? Sha256,string? Failure);
    public sealed record Node(int Id,string Kind,string Name,string Path,int Parent,int Offset,int Bytes,string Sha256);
    public static string SafePath(string root,string file) {
        if(!PackageFiles.IsRelative(file))throw new InvalidDataException("Unsafe relative path: "+file);
        var full=Path.GetFullPath(Path.Combine(root,file));
        if(!full.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Path escapes root.");
        var cursor=new FileInfo(full) as FileSystemInfo;
        while(cursor!=null) {if((cursor.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Redirected source path.");cursor=cursor is FileInfo f?f.Directory:((DirectoryInfo)cursor).Parent;}
        return full;
    }
    public static Row[] Load(string inventory) => File.ReadLines(inventory).Select(line=>{
        using var j=JsonDocument.Parse(line);var e=j.RootElement;var file=e.GetProperty("file").GetString()!;
        if(!PackageFiles.IsRelative(file))throw new InvalidDataException("Unsafe inventory path.");
        string? full=null;
        if(e.TryGetProperty("proof",out var p)&&p.ValueKind==JsonValueKind.Object&&p.TryGetProperty("sha256",out var h))full=h.GetString();
        return new Row(file,e.GetProperty("bytes").GetInt64(),e.GetProperty("prefixBytes").GetInt32(),e.GetProperty("prefixSha256").GetString()!,full);
    }).ToArray();
    public static Validation Check(string root,Row row,bool full) {
        try {
            var path=SafePath(root,row.File);using var s=File.OpenRead(path);
            if(s.Length!=row.Bytes)throw new InvalidDataException("Source size changed since inventory.");
            if(row.PrefixBytes<0||row.PrefixBytes>8)throw new InvalidDataException("Invalid inventory prefix length.");
            var b=new byte[row.PrefixBytes];s.ReadExactly(b);
            if(PackageTable.Hash(b)!=row.PrefixSha256)throw new InvalidDataException("Source prefix changed since inventory.");
            string? hash=full?PackageFiles.Digest(path):null;
            if(full&&row.FullSha256!=null&&hash!=row.FullSha256)throw new InvalidDataException("Source full hash changed since inventory.");
            return new(row.File,row.Bytes,hash,null);
        } catch(Exception ex) {return new(row.File,row.Bytes,null,ex.GetType().Name+": "+ex.Message);}
    }
    public static Node[] Nodes(PackageTable table)=>table.Exports.Where(e=>e.Kind is "World" or "Level" or "LevelStreamingKismet" or "LevelStreamingAlwaysLoaded" or "Sequence" || e.Kind.Contains("Seq",StringComparison.OrdinalIgnoreCase)||e.Kind.Contains("Streaming",StringComparison.OrdinalIgnoreCase)).Select(e=>new Node(e.Id,e.Kind,e.Name,table.ObjectPath(e.Id),e.Parent,e.Offset,e.Bytes,e.Sha256)).ToArray();
    static object Fields(TaggedProperties tags)=>tags.Items.Select(t=>new {name=t.Name.Text,type=t.Type.Text,t.Offset,t.DeclaredSize,value=t.Value,opaque=t.Value==null});
    static object? Connections(PropertyPackage pp,int id,int start,bool enabled) {
        if(!enabled)return null;
        try {
            var result=SequenceConnectionReader.Read(pp,id,start);
            return new {status="read",outputLinks=result.OutputLinks?.Select(o=>new {o.Index,o.LinkDesc,linkedOp=o.LinkedOp?.Index,o.InputLinkIdx,properties=Fields(o.Properties),links=o.Links?.Select(l=>new {l.Index,linkedOp=l.LinkedOp?.Index,l.InputLinkIdx,properties=Fields(l.Properties)}).ToArray()}).ToArray()} as object;
        }catch(Exception ex){return new {status="failed",failure=ex.GetType().Name+": "+ex.Message};}
    }
    static object ReadProperties(PropertyPackage pp,int id,int start,bool connections) {
        try {var tags=pp.ReadTagged(id,start);return new {id,start,status="read",properties=Fields(tags),connections=Connections(pp,id,start,connections),tailBytes=tags.NativeTail.Length} as object;}
        catch(Exception ex){return new {id,start,status="failed",failure=ex.GetType().Name+": "+ex.Message};}
    }
}
