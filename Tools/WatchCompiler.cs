// Compiled by the installed Unity SDK outside Assets. This compiler lives only
// for one watch session. It never writes to Bee or to the build/compile cache.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

sealed class WatchCompiler
{
    readonly CSharpParseOptions options;
    CSharpCompilation compilation;

    WatchCompiler(string path, Dictionary<string, MetadataReference> cache)
    {
        var args=CSharpCommandLineParser.Default.Parse(new[]{"@"+path}, Environment.CurrentDirectory, null);
        foreach (var error in args.Errors)
            if (error.Severity==DiagnosticSeverity.Error) throw new InvalidOperationException(error.ToString());
        options=args.ParseOptions;
        MetadataReference Resolve(CommandLineReference reference)
        {
            string file=Path.GetFullPath(reference.Reference);
            if (!cache.TryGetValue(file,out var value)) cache[file]=value=MetadataReference.CreateFromFile(file);
            return value;
        }
        var trees=args.SourceFiles.AsParallel().AsOrdered().Select(file=>
            CSharpSyntaxTree.ParseText(File.ReadAllText(file.Path),options,file.Path)).ToArray();
        compilation=CSharpCompilation.Create("Watch",trees,args.MetadataReferences.Select(Resolve),args.CompilationOptions);
    }

    CSharpCompilation Update(string name)
    {
        // Re-read contents even for atomic saves and edits preserving timestamps.
        foreach (var tree in compilation.SyntaxTrees)
        {
            var text=File.ReadAllText(tree.FilePath);
            if (tree.GetText().ToString()!=text)
                compilation=compilation.ReplaceSyntaxTree(tree,CSharpSyntaxTree.ParseText(text,options,tree.FilePath));
        }
        return compilation.WithAssemblyName(name);
    }

    static string[] Emit(CSharpCompilation code,string path)
    {
        using var file=File.Create(path);
        var result=code.Emit(file);
        return result.Diagnostics.Where(d=>d.Severity==DiagnosticSeverity.Error).Take(30).Select(d=>d.ToString()).ToArray();
    }

    static void Main(string[] args)
    {
        string folder=args[0];
        var cache=new Dictionary<string,MetadataReference>();
        var game=new WatchCompiler(Path.Combine(folder,"game.rsp"),cache);
        var imported=MetadataReference.CreateFromFile(Path.GetFullPath("Library/ScriptAssemblies/Siltline.Simulation.dll"),
            MetadataReferenceProperties.Assembly.WithAliases(new[]{"Imported"}));
        game.compilation=game.compilation.AddReferences(imported);
        var editor=new WatchCompiler(Path.Combine(folder,"editor.rsp"),cache);
        // Mono retains loaded assemblies until the editor exits. Give both
        // assemblies a new identity so a test cannot bind to the previous save.
        while (Console.ReadLine() is string id)
        {
            string name="FieldChecks"+id;
            var friend=CSharpSyntaxTree.ParseText($"[assembly:System.Runtime.CompilerServices.InternalsVisibleTo(\"{name}\")]",game.options);
            var runtime=game.Update("FieldGame"+id).AddSyntaxTrees(friend);
            var checks=editor.Update(name).AddReferences(runtime.ToMetadataReference());
            var task=Task.Run(()=>Emit(checks,Path.Combine(folder,"editor.dll")));
            var errors=Emit(runtime,Path.Combine(folder,"game.dll")).Concat(task.Result).ToArray();
            foreach(var error in errors) Console.WriteLine(error);
            Console.WriteLine(errors.Length==0 ? "ready" : "failed");
        }
    }
}
