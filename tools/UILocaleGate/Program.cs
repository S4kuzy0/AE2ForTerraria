using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class Program
{
    private sealed record Finding(string file, int line, int column, string rule, string value);

    // This gate checks source text, not values received from a server or drawn on screen.
    private static bool HasHan(string text) => text.EnumerateRunes().Any(r => r.Value is
        >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF or >= 0x20000 and <= 0x323AF);
    private static bool IsModTextFallback(LiteralExpressionSyntax node)
    {
        if (node.Parent is not ArgumentSyntax a || a.Parent is not ArgumentListSyntax list ||
            list.Parent is not InvocationExpressionSyntax call ||
            call.Expression is not MemberAccessExpressionSyntax method ||
            method.Name.Identifier.ValueText is not ("Get" or "Safe" or "Format")) return false;
        string owner=method.Expression.ToString();
        bool relative=owner=="Systems.ModText" && node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>()
            .Any(n=>n.Name.ToString()=="AE2ForTerraria.UI");
        if (!relative && owner is not ("ModText" or "AE2ForTerraria.Systems.ModText" or "global::AE2ForTerraria.Systems.ModText")) return false;
        return a.NameColon != null ? a.NameColon.Name.Identifier.ValueText=="fallback" : list.Arguments.IndexOf(a)==1;
    }
    private static List<Finding> Audit(string file, string text)
    {
        var tree=CSharpSyntaxTree.ParseText(text,path:file);
        var findings=new List<Finding>();
        void Flag(Location where, string code,string value) {
            var loc=where.GetLineSpan().StartLinePosition;
            findings.Add(new(file,loc.Line+1,loc.Character+1,code,value));
        }
        foreach(var d in tree.GetDiagnostics().Where(d=>d.Severity==DiagnosticSeverity.Error))
            Flag(d.Location,"parse-error",d.GetMessage());
        foreach(var node in tree.GetRoot().DescendantNodes()) {
            if(node is LiteralExpressionSyntax s && s.IsKind(SyntaxKind.StringLiteralExpression) && HasHan(s.Token.ValueText) && !IsModTextFallback(s))
                Flag(s.GetLocation(),"unlocalized-han",s.Token.ValueText);
            else if(node is InterpolatedStringTextSyntax t && HasHan(t.TextToken.ValueText))
                Flag(t.GetLocation(),"unlocalized-han",t.TextToken.ValueText);
        }
        return findings;
    }
    private static int SelfTest() {
        (string code,int raw,int parse)[] cases = [
            ("Show(\"硬编码\");",1,0), ("Show(\"\\u4E2D\");",1,0), ("// 注释\nShow(\"OK\");",0,0),
            ("Show(ModText.Get(\"Key\",\"中\"));",0,0), ("Show(ModText.Get(fallback: \"中\", key: \"Key\"));",0,0),
            ("Show(ModText.Format(\"Key\",\"值 {0}\", \"错\"));",1,0),
            ("Show(ModText.Format(\"Key\", Other(\"错\")));",1,0), ("Show(Other.Get(\"Key\",\"错\"));",1,0), ("Show(Systems.ModText.Get(\"Key\",\"中\"));",0,0),
            ("Show(global::AE2ForTerraria.Systems.ModText.Safe(\"X\",\"回退\"));",0,0), ("Show(@\"有\"\"引号\");",1,0), ("Show(\"\"\"古文\"\"\");",1,0), ("Show($\"数量：{n}\");",1,0),
            ("Show(\"x\";",0,1)];
        foreach(var (code,raw,parse) in cases) {
            var findings=Audit("fixture.cs", "namespace AE2ForTerraria.UI; class C { void F() { "+code+" } }");
            if(findings.Count(f=>f.rule=="unlocalized-han")!=raw || (findings.Any(f=>f.rule=="parse-error")?1:0)!=parse) {
                Console.Error.WriteLine($"FAIL {code}: "+JsonSerializer.Serialize(findings));return 1;
            }
        }
        if (Audit("outside.cs", "namespace Other; class C { void F() { Show(Systems.ModText.Get(\"K\",\"中\")); } }")
            .Count(f=>f.rule=="unlocalized-han")!=1) return 1;
        Console.WriteLine($"{cases.Length+1} source fixtures passed.");return 0;
    }
    public static int Main(string[] args) {
        Console.OutputEncoding=new UTF8Encoding(false);
        if(args.SequenceEqual(["--self-test"])) return SelfTest();
        bool json=args.Contains("--json");
        var inputs=args.Where(x=>x!="--json").ToArray();
        if(inputs.Length==0 || inputs.Any(x=>x.StartsWith("--"))) {
            Console.Error.WriteLine("Usage: UILocaleGate [--json] <panel.cs> [...] | --self-test");return 2;
        }
        var findings=new List<Finding>();
        try {
            foreach(string f in inputs) findings.AddRange(Audit(f,File.ReadAllText(f,new UTF8Encoding(false,true))));
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or DecoderFallbackException) {
            Console.Error.WriteLine(ex.Message);return 2;
        }
        if(json) Console.WriteLine(JsonSerializer.Serialize(new {files=inputs.Length, findings}));
        else {
            foreach(var f in findings) Console.WriteLine($"{f.file}:{f.line}:{f.column}: {f.rule} {f.value}");
            Console.WriteLine($"{inputs.Length} file(s); {findings.Count} finding(s).");
        }
        return findings.Count!=0?1:0;
    }
}
