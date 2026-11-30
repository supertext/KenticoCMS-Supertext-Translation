// Checks that every Xperience member the package calls still exists, with the same parameters, in a newer
// Xperience refresh. The package is compiled against the oldest supported version (31.0.0); a method that
// changed its signature later (even by gaining an optional parameter) binds at compile time but throws
// MissingMethodException in the CMS. Run through scripts/check-xperience-api.sh (CI does, against 31.*).
// Arguments: <package dll> <directories with the newer Xperience assemblies and the ASP.NET Core runtime...>
using System.Collections.Immutable;
using Path = System.IO.Path;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
var ours = args[0];
var paths = args.Skip(1).SelectMany(d => Directory.GetFiles(d, "*.dll", SearchOption.AllDirectories))
    .Concat(Directory.GetFiles(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "*.dll"))
    .GroupBy(Path.GetFileName).Select(g => g.First()).ToList();
using var mlc = new MetadataLoadContext(new PathAssemblyResolver(paths));
var kentico = paths.Where(p => Path.GetFileName(p).StartsWith("CMS.") || Path.GetFileName(p).StartsWith("Kentico."))
    .Select(p => { try { return mlc.LoadFromAssemblyPath(p); } catch { return null; } }).Where(a => a != null).ToList();
Type? Find(string full) { foreach (var a in kentico) { var t = a!.GetType(full); if (t != null) return t; } return null; }
using var pe = new PEReader(File.OpenRead(ours));
var md = pe.GetMetadataReader();
var prov = new Names();
int bad = 0, n = 0;
foreach (var h in md.MemberReferences)
{
    var mr = md.GetMemberReference(h);
    string name = md.GetString(mr.Name);
    string parent;
    if (mr.Parent.Kind == HandleKind.TypeReference) parent = Full(md, (TypeReferenceHandle)mr.Parent);
    else if (mr.Parent.Kind == HandleKind.TypeSpecification) { parent = md.GetTypeSpecification((TypeSpecificationHandle)mr.Parent).DecodeSignature(prov, null); parent = parent.Split('<')[0]; }
    else continue;
    if (!(parent.StartsWith("CMS.") || parent.StartsWith("Kentico."))) continue;
    n++;
    var type = Find(parent);
    if (type == null) { bad++; Console.WriteLine($"MISSING TYPE {parent} (for {name})"); continue; }
    const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
    if (mr.GetKind() == MemberReferenceKind.Field) { if (Fields(type).All(f => f.Name != name)) { bad++; Console.WriteLine($"MISSING FIELD {parent}::{name}"); } continue; }
    var sig = mr.DecodeMethodSignature(prov, null);
    var want = sig.ParameterTypes.Select(Short).ToList();
    IEnumerable<MethodBase> cands = name == ".ctor" ? type.GetConstructors(all) : Methods(type).Where(m => m.Name == name);
    bool ok = cands.Any(m => { var ps = m.GetParameters(); return ps.Length == want.Count && ps.Select((p, i) => Short(TName(p.ParameterType)) == want[i] || want[i].StartsWith("!")).All(x => x); });
    if (!ok) { bad++; Console.WriteLine($"MISSING {parent}::{name}({string.Join(", ", want)})  have: {string.Join(" | ", cands.Select(m => "(" + string.Join(", ", m.GetParameters().Select(p => Short(TName(p.ParameterType)))) + ")"))}"); }
}
Console.WriteLine(bad == 0 ? $"All {n} Xperience members the package uses exist in this version." : $"{bad} of {n} Xperience members the package uses don't exist in this version: call them through Services/XperienceCompat.cs.");
return bad == 0 ? 0 : 1;
static IEnumerable<MethodInfo> Methods(Type t) { for (var x = t; x != null; x = x.BaseType) foreach (var m in x.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly)) yield return m; if (t.IsInterface) foreach (var i in t.GetInterfaces()) foreach (var m in i.GetMethods()) yield return m; }
static IEnumerable<FieldInfo> Fields(Type t) { for (var x = t; x != null; x = x.BaseType) foreach (var f in x.GetFields(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly)) yield return f; }
static string TName(Type t) => t.IsGenericParameter ? "!" : (t.IsGenericType ? t.GetGenericTypeDefinition().FullName!.Split('`')[0] : (t.FullName ?? t.Name));
static string Short(string s) { s = s.Split('<')[0]; var i = s.LastIndexOf('.'); return (i >= 0 ? s[(i + 1)..] : s).Split('`')[0].TrimEnd('&'); }
static string Full(MetadataReader md, TypeReferenceHandle t) { var r = md.GetTypeReference(t); var ns = md.GetString(r.Namespace); var nm = md.GetString(r.Name); if (r.ResolutionScope.Kind == HandleKind.TypeReference) return Full(md, (TypeReferenceHandle)r.ResolutionScope) + "+" + nm; return ns + "." + nm; }
class Names : ISignatureTypeProvider<string, object?>
{
    public string GetArrayType(string e, ArrayShape s) => e + "[]";
    public string GetByReferenceType(string e) => e;
    public string GetFunctionPointerType(MethodSignature<string> s) => "fnptr";
    public string GetGenericInstantiation(string g, ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">";
    public string GetGenericMethodParameter(object? c, int i) => "!!" + i;
    public string GetGenericTypeParameter(object? c, int i) => "!" + i;
    public string GetModifiedType(string m, string u, bool r) => u;
    public string GetPinnedType(string e) => e;
    public string GetPointerType(string e) => e + "*";
    public string GetPrimitiveType(PrimitiveTypeCode t) => t switch { PrimitiveTypeCode.Boolean => "Boolean", PrimitiveTypeCode.Int32 => "Int32", PrimitiveTypeCode.Int64 => "Int64", PrimitiveTypeCode.String => "String", PrimitiveTypeCode.Object => "Object", PrimitiveTypeCode.Void => "Void", PrimitiveTypeCode.Double => "Double", PrimitiveTypeCode.Byte => "Byte", _ => t.ToString() };
    public string GetSZArrayType(string e) => e + "[]";
    public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) { var d = r.GetTypeDefinition(h); return r.GetString(d.Namespace) + "." + r.GetString(d.Name); }
    public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) { var d = r.GetTypeReference(h); return r.GetString(d.Namespace) + "." + r.GetString(d.Name); }
    public string GetTypeFromSpecification(MetadataReader r, object? c, TypeSpecificationHandle h, byte k) => r.GetTypeSpecification(h).DecodeSignature(this, c);
}
