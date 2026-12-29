// Finds code nobody uses, over the game, its checks and the editor together and for every kind of build.
//   Unused.dll <folder with the compiler's .rsp files> <checkout> [list]
// It follows every use from the places Unity and the player start (messages, attributes, names in scripts) and
// reports what is never reached. Without "list" it compares with Tools/unused.txt and fails on anything new.
// Tools/unused.txt holds what was there before and what has to stay, with the reason behind the last tab.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

static class Unused
{
    // One build: its defines on top of the compiler's own list.
    sealed record Build(string Name,string Folder,string[] Without,string[] With);
    static readonly string[] Mac={ "UNITY_STANDALONE_OSX","PLATFORM_STANDALONE_OSX" };
    static readonly Build[] Builds=
    {
        new("editor",".",new string[0],new string[0]),
        new("checks","player",new string[0],new string[0]),
        new("watch","player",new[]{"ENABLE_MONO"},new[]{"SILTLINE_WATCH","ENABLE_IL2CPP"}),
        new("mac","player",new[]{"SILTLINE_CHECKS","ENABLE_MONO"},new[]{"ENABLE_IL2CPP"}),
        new("windows","player",Mac.Append("SILTLINE_CHECKS").ToArray(),new[]{"UNITY_STANDALONE_WIN"}),
        new("windows checks","player",Mac,new[]{"UNITY_STANDALONE_WIN"}),
        new("linux","player",Mac.Append("SILTLINE_CHECKS").ToArray(),new[]{"UNITY_STANDALONE_LINUX"}),
        new("web","player",Mac.Concat(new[]{"SILTLINE_CHECKS","UNITY_STANDALONE","ENABLE_MONO"}).ToArray(),
            new[]{"UNITY_WEBGL","ENABLE_IL2CPP"}),
    };
    static readonly HashSet<string> Released=new(){ "mac","windows","linux","web" };

    sealed class Member
    {
        internal string Kind, Name, File, Type;
        internal int Line, Lines;
        internal bool Root, Fixed, Release, Zero;
        internal string Forwards;
        internal string[] Params;
    }

    static readonly ConcurrentDictionary<string,Member> members=new();
    static readonly ConcurrentDictionary<string,(int seen,int needless,int line,string text)> usings=new();
    static readonly ConcurrentDictionary<string,byte> cast=new(), plain=new(), typesUsed=new();
    static HashSet<string> named, words;
    static string repo;

    static readonly HashSet<string> Messages=new((
        "Awake Start Update LateUpdate FixedUpdate OnEnable OnDisable OnDestroy OnGUI OnValidate Reset OnApplicationFocus "+
        "OnApplicationPause OnApplicationQuit OnPreCull OnPreRender OnPostRender OnRenderObject OnWillRenderObject OnRenderImage "+
        "OnBecameVisible OnBecameInvisible OnDrawGizmos OnDrawGizmosSelected OnAudioFilterRead OnRectTransformDimensionsChange "+
        "OnTransformChildrenChanged OnTransformParentChanged OnCanvasGroupChanged OnParticleSystemStopped OnCollisionEnter "+
        "OnTriggerEnter OnMouseDown OnPreprocessModel OnPostprocessModel OnPreprocessTexture OnPostprocessTexture OnPreprocessAudio "+
        "OnPostprocessAudio OnPreprocessAsset OnPostprocessAllAssets OnPostprocessMeshHierarchy OnPreprocessAnimation "+
        "OnPostprocessAnimation OnPostprocessMaterial OnAssignMaterialModel OnPostprocessGameObjectWithUserProperties "+
        "OnPreprocessMaterialDescription CreateGUI OnFocus OnLostFocus OnInspectorUpdate OnSelectionChange OnHierarchyChange "+
        "OnProjectChange OnInspectorGUI OnSceneGUI").Split(' '));
    static readonly HashSet<string> Silent=new(){ "MethodImpl","Serializable","NonSerialized","Obsolete","ThreadStatic","StructLayout","Flags","HideInInspector","Conditional","FormerlySerializedAs","NotNullWhen","DisallowMultipleComponent" };

    static int Main(string[] args)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        repo=Path.GetFullPath(args[1])+"/";
        named=Names(args.Skip(2).Where(Directory.Exists));
        var cache=new ConcurrentDictionary<string,MetadataReference>();
        var texts=new ConcurrentDictionary<string,Microsoft.CodeAnalysis.Text.SourceText>();
        Parallel.ForEach(Builds,build =>
        {
            var game=Compile(args[0]+"/"+build.Folder,build,cache,texts);
            Read(game,build);
            if (build.Name!="editor") return;
            Read(Compile(args[0],build,cache,texts,game),build);
        });
        Console.Error.WriteLine($"read {members.Count} members in {clock.Elapsed.TotalSeconds:F0} s");
        var found=Report().ToList();
        if (args.Contains("list"))
        {
            foreach (var x in found) Console.WriteLine(string.Join("\t",x.kind,x.key,x.file+":"+x.line,x.lines,x.note));
            return 0;
        }
        var known=File.Exists(repo+"Tools/unused.txt") ? File.ReadLines(repo+"Tools/unused.txt").Where(l=>l.Length>0 && l[0]!='#')
            .Select(l=>l.Split('\t')).ToDictionary(c=>c[0]+"\t"+c[1],c=>c.Length>2 ? c[2] : "") : new();
        var gates=new HashSet<string>{ "dead","write-only","parameter","enum","using","type" };
        var now=found.Where(x=>gates.Contains(x.kind)).ToList();
        var fresh=now.Where(x=>!known.ContainsKey(x.kind+"\t"+x.key)).ToList();
        foreach (var x in fresh) Console.WriteLine($"{x.file}:{x.line}: nobody uses this ({x.kind}): {x.key} {x.note}".TrimEnd());
        var keys=now.Select(x=>x.kind+"\t"+x.key).ToHashSet();
        var gone=known.Keys.Where(k=>!keys.Contains(k)).ToList();
        foreach (var k in gone) Console.Error.WriteLine("no longer in the code, take it out of Tools/unused.txt: "+k.Replace('\t',' '));
        Console.WriteLine($"unused code: {fresh.Count} new, {known.Count-gone.Count} known, {clock.Elapsed.TotalSeconds:F0} s");
        return fresh.Count>0 ? 1 : 0;
    }

    // Names that scripts, scenes and web pages call by text.
    static HashSet<string> Names(IEnumerable<string> extra)
    {
        var set=new HashSet<string>();
        words=new();
        void Take(string file)
        {
            var text=File.ReadAllText(file);
            if (!file.EndsWith(".unity") && !file.EndsWith(".prefab")) foreach (Match m in Regex.Matches(text,@"[A-Za-z_]\w+")) words.Add(m.Value);
            if (file.EndsWith(".md")) return;
            foreach (Match m in Regex.Matches(text,@"[A-Za-z_]\w+\.([A-Za-z_]\w+)|m_MethodName: (\w+)|SendMessage\('\w+', ?'(\w+)'"))
                for (int i=1;i<4;i++) if (m.Groups[i].Success) set.Add(m.Groups[i].Value);
        }
        foreach (var file in new[]{"Tools","docs"}.Where(f=>Directory.Exists(repo+f)).SelectMany(f=>Directory.EnumerateFiles(repo+f,"*",SearchOption.AllDirectories)))
            if (Path.GetExtension(file) is ".py" or ".sh" or ".cs" or ".md" && Path.GetFileName(file)!="Unused.cs") Take(file);
        foreach (var file in Directory.EnumerateFiles(repo+"Assets","*",SearchOption.AllDirectories))
            if (Path.GetExtension(file) is ".unity" or ".prefab" or ".jslib") Take(file);
        foreach (var folder in extra)
            foreach (var file in Directory.EnumerateFiles(folder,"*.cs",SearchOption.AllDirectories)) Take(file);
        return set;
    }

    // All assemblies of the game are read as one, whatever they are split into. The editor's own code comes on top.
    static CSharpCompilation Compile(string folder,Build build,ConcurrentDictionary<string,MetadataReference> cache,
        ConcurrentDictionary<string,Microsoft.CodeAnalysis.Text.SourceText> texts,CSharpCompilation game=null)
    {
        var defines=new HashSet<string>(build.With);
        var files=new List<string>();
        var refs=new List<MetadataReference>();
        var responses=Directory.GetFiles(folder,"*.rsp");
        var own=responses.Select(Path.GetFileNameWithoutExtension).ToHashSet();
        foreach (var line in responses.OrderBy(f=>f).SelectMany(File.ReadLines).Select(l=>l.Trim()).Distinct())
        {
            string Rest(int n) => line[n..].Trim('"');
            if (line.StartsWith("-define:")) foreach (var d in Rest(8).Split(';',',')) { if (!build.Without.Contains(d)) defines.Add(d); }
            else if (line.StartsWith("-r:") || line.StartsWith("-reference:"))
            {
                var path=Rest(line.IndexOf(':')+1);
                if (!own.Contains(Path.GetFileName(path).Split(".ref.dll")[0].Split(".dll")[0]) && File.Exists(path)) refs.Add(cache.GetOrAdd(path,p=>MetadataReference.CreateFromFile(p)));
            }
            else if (line.EndsWith(".cs\"") && line.Contains("/Editor/")==(game!=null)) files.Add(line.Trim('"'));
        }
        if (game!=null) refs.Add(game.ToMetadataReference());
        // The .rsp names the compiler's own copy of the sources; every name is kept from Assets on.
        var options=new CSharpParseOptions(LanguageVersion.Preview,DocumentationMode.Parse,preprocessorSymbols:defines);
        var trees=new SyntaxTree[files.Count];
        Parallel.For(0,files.Count,i =>
        {
            var text=texts.GetOrAdd(files[i],f=>Microsoft.CodeAnalysis.Text.SourceText.From(File.ReadAllText(f)));
            trees[i]=CSharpSyntaxTree.ParseText(text,options,files[i][files[i].IndexOf("Assets/",StringComparison.Ordinal)..]);
        });
        return CSharpCompilation.Create(game==null ? "Game" : own.First(n=>n.Contains("Editor")),trees,refs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,allowUnsafe:true,concurrentBuild:true,
                metadataImportOptions:MetadataImportOptions.All));
    }

    static ISymbol Source(ISymbol s)
    {
        if (s==null) return null;
        s=s.OriginalDefinition;
        if (s is IMethodSymbol m)
        {
            if (m.ReducedFrom!=null) s=m=m.ReducedFrom.OriginalDefinition;
            if (m.AssociatedSymbol!=null) s=m.AssociatedSymbol;
            else if (m.PartialDefinitionPart!=null) s=m.PartialDefinitionPart;
        }
        return s;
    }
    static string Key(ISymbol s)
    {
        s=Source(s);
        if (s==null || s.IsImplicitlyDeclared && s is not IPropertySymbol) return null;
        var at=s.Locations.Length>0 ? s.Locations[0] : null;
        return at?.IsInSource==true ? at.SourceTree.FilePath+":"+at.SourceSpan.Start : null;
    }

    static bool From(ITypeSymbol t,params string[] names)
    {
        for (;t!=null;t=t.BaseType) if (names.Contains(t.Name)) return true;
        return false;
    }

    static void Read(CSharpCompilation code,Build build)
    {
        bool release=Released.Contains(build.Name);
        Parallel.ForEach(code.SyntaxTrees,tree =>
        {
            var root=tree.GetRoot();
            // A file without #if reads the same in every build. One of them is enough.
            if (build.Name!="mac" && code.AssemblyName=="Game" && !root.ContainsDirectives) return;
            var model=code.GetSemanticModel(tree);
            foreach (var node in root.DescendantNodes())
            {
                if (node is TypeDeclarationSyntax or EnumDeclarationSyntax or DelegateDeclarationSyntax) Declare(model.GetDeclaredSymbol(node),node,release);
                else if (node is BaseMethodDeclarationSyntax or PropertyDeclarationSyntax or IndexerDeclarationSyntax or EnumMemberDeclarationSyntax or LocalFunctionStatementSyntax or EventDeclarationSyntax)
                    Declare(model.GetDeclaredSymbol(node),node,release);
                else if (node is VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } field) Declare(model.GetDeclaredSymbol(field),field,release);
                else if (node is ParameterSyntax { Parent.Parent: RecordDeclarationSyntax record } part && model.GetDeclaredSymbol(part) is IParameterSymbol p)
                    foreach (var x in p.ContainingType.GetMembers(p.Name)) if (x is IPropertySymbol) Declare(x,part,release);
                if (node is IdentifierNameSyntax or GenericNameSyntax && node is SimpleNameSyntax name && !name.IsVar) typesUsed.TryAdd(name.Identifier.ValueText+"@"+Around(name),0);
            }
            // Every separate piece of code: bodies, starting values, defaults and what attributes are given.
            foreach (var node in root.DescendantNodes(n => n is not (BlockSyntax or ArrowExpressionClauseSyntax)))
            {
                SyntaxNode piece=node switch
                {
                    BaseMethodDeclarationSyntax { Body:not null } or BaseMethodDeclarationSyntax { ExpressionBody:not null }=>node,
                    ConstructorInitializerSyntax=>null,
                    BlockSyntax { Parent:AccessorDeclarationSyntax }=>node,
                    ArrowExpressionClauseSyntax { Parent:not BaseMethodDeclarationSyntax }=>node,
                    EqualsValueClauseSyntax=>node,
                    AttributeSyntax=>node,
                    PrimaryConstructorBaseTypeSyntax=>node,
                    _=>null
                };
                if (piece==null) continue;
                var owner=Owner(model,piece);
                if (piece is AttributeSyntax a)
                {
                    if (owner!=null && Key(model.GetSymbolInfo(a).Symbol) is string made) uses.GetOrAdd(made,_=>new()).AddOrUpdate(owner,release,(_,was)=>was||release);
                    if (a.ArgumentList!=null) foreach (var x in a.ArgumentList.Arguments) Walk(model.GetOperation(x.Expression),owner,release);
                    continue;
                }
                Walk(model.GetOperation(piece),owner,release);
            }
            foreach (var d in model.GetDiagnostics())
                if (d.Id=="CS8019")
                {
                    int line=d.Location.GetLineSpan().StartLinePosition.Line;
                    usings.AddOrUpdate(tree.FilePath+":"+line,_=>(0,1,line+1,tree.GetText().Lines[line].ToString().Trim()),(_,x)=>(x.seen,x.needless+1,x.line,x.text));
                }
            foreach (var u in root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<UsingDirectiveSyntax>())
            {
                int line=u.GetLocation().GetLineSpan().StartLinePosition.Line;
                usings.AddOrUpdate(tree.FilePath+":"+line,_=>(1,0,line+1,u.ToString()),(_,x)=>(x.seen+1,x.needless,x.line,x.text));
            }
        });
    }

    static string Around(SyntaxNode n) => n.Ancestors().OfType<BaseTypeDeclarationSyntax>().LastOrDefault()?.Identifier.ValueText;

    static string Owner(SemanticModel model,SyntaxNode node)
    {
        foreach (var n in node.AncestorsAndSelf())
            if (n is BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax or EnumMemberDeclarationSyntax or BaseTypeDeclarationSyntax or LocalFunctionStatementSyntax ||
                n is VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax })
                return Key(model.GetDeclaredSymbol(n));
        return null;
    }

    static string Signature(ISymbol s) => s.ToDisplayString(new SymbolDisplayFormat(
        typeQualificationStyle:SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        memberOptions:SymbolDisplayMemberOptions.IncludeContainingType|SymbolDisplayMemberOptions.IncludeParameters,
        parameterOptions:SymbolDisplayParameterOptions.IncludeType,
        miscellaneousOptions:SymbolDisplayMiscellaneousOptions.UseSpecialTypes)).Replace("?","");

    static void Declare(ISymbol s,SyntaxNode node,bool release)
    {
        s=Source(s);
        var key=Key(s);
        if (key==null) return;
        var m=members.GetOrAdd(key,_=>
        {
            var span=node.GetLocation().GetLineSpan();
            var whole=node is VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Variables.Count:1 } } ? node.Parent.Parent : node;
            var made=new Member { File=span.Path, Line=s.Locations[0].GetLineSpan().StartLinePosition.Line+1,
                Lines=whole.GetLocation().GetLineSpan() is var w ? w.EndLinePosition.Line-w.StartLinePosition.Line+1 : 1,
                Name=s is IMethodSymbol { MethodKind:MethodKind.LocalFunction } local ? Signature(local.ContainingSymbol)+"/"+local.Name : Signature(s),
                Type=(s as INamedTypeSymbol ?? s.ContainingType)?.Name,
                Kind=s switch { INamedTypeSymbol=>"type", IFieldSymbol { ContainingType.TypeKind:TypeKind.Enum }=>"enum", IFieldSymbol=>"field",
                    IPropertySymbol=>"property", IMethodSymbol { MethodKind:MethodKind.LocalFunction }=>"local", IMethodSymbol=>"method", _=>"other" } };
            // The first name of an enum is what a field starts with.
            made.Zero=s is IFieldSymbol { ContainingType.TypeKind:TypeKind.Enum, ConstantValue:{} v } && Convert.ToInt64(v)==0;
            if (s is IMethodSymbol method)
            {
                made.Params=method.Parameters.Select(p=>p.Name).ToArray();
                made.Forwards=Forward(method,node);
            }
            return made;
        });
        lock (m)
        {
            m.Release|=release;
            m.Root|=Starts(s);
            m.Fixed|=Bound(s);
            // Calling the base calls whatever replaced it.
            foreach (var up in Replaces(s)) if (Key(up) is string k) Reach(k,key,release);
        }
        if (s is INamedTypeSymbol t && (t.GetAttributes().Any(a=>a.AttributeClass?.Name is "SerializableAttribute" or "StructLayoutAttribute"))) plain.TryAdd(key,0);
    }

    static readonly ConcurrentDictionary<string,ConcurrentDictionary<string,bool>> replaced=new();
    static void Reach(string from,string to,bool release) =>
        replaced.GetOrAdd(from,_=>new()).AddOrUpdate(to,release,(_,was)=>was||release);

    static IEnumerable<ISymbol> Replaces(ISymbol s)
    {
        if (s is IMethodSymbol { OverriddenMethod:{} m }) yield return m;
        if (s is IPropertySymbol { OverriddenProperty:{} p }) yield return p;
        if (s.ContainingType!=null && s is IMethodSymbol or IPropertySymbol or IEventSymbol)
            foreach (var i in s.ContainingType.AllInterfaces)
                foreach (var x in i.GetMembers(s.Name.Split('.').Last()))
                    if (SymbolEqualityComparer.Default.Equals(s.ContainingType.FindImplementationForInterfaceMember(x),s)) yield return x;
    }

    // Unity, .NET, a script or a scene calls it.
    static bool Starts(ISymbol s)
    {
        if (s.GetAttributes().Any(a=>!Silent.Contains(a.AttributeClass?.Name.Replace("Attribute","") ?? "")) && s is not INamedTypeSymbol) return true;
        if (s is IMethodSymbol m)
        {
            if (m.MethodKind is MethodKind.StaticConstructor or MethodKind.Conversion or MethodKind.Destructor || m.IsExtern) return true;
            if (m.Name=="Main") return true;
            if (Messages.Contains(m.Name) && From(m.ContainingType,"MonoBehaviour","ScriptableObject","AssetPostprocessor","EditorWindow","Editor","ScriptedImporter")) return true;
        }
        // `siltline.py check <name>` starts any method of FieldChecks; one that no script or document names is lost.
        if (s.ContainingType?.Name=="FieldChecks" && s is IMethodSymbol { IsStatic:true } && words.Contains(s.Name)) return true;
        // Scenes and assets fill these in.
        if (s is IFieldSymbol { IsStatic:false, DeclaredAccessibility:Accessibility.Public, IsReadOnly:false } && From(s.ContainingType,"MonoBehaviour","ScriptableObject")) return true;
        return Replaces(s).Any(x=>Key(x)==null) || s.Kind!=SymbolKind.NamedType && !(s is IFieldSymbol) && named.Contains(s.Name);
    }

    // Its parameters aren't its own choice.
    static bool Bound(ISymbol s) => s is IMethodSymbol m && (m.IsVirtual || m.IsAbstract || m.IsOverride || m.IsExtern || m.PartialImplementationPart!=null ||
        m.MethodKind is MethodKind.UserDefinedOperator or MethodKind.Conversion || Starts(s) || Replaces(s).Any() || m.ContainingType.TypeKind==TypeKind.Interface);

    // A method whose whole body hands its own parameters on, in order.
    static string Forward(IMethodSymbol m,SyntaxNode node)
    {
        var (body,arrow)=node switch { BaseMethodDeclarationSyntax b=>(b.Body,b.ExpressionBody), LocalFunctionStatementSyntax l=>(l.Body,l.ExpressionBody), _=>(null,null) };
        var e=arrow?.Expression;
        if (e==null && body?.Statements.Count==1) e=body.Statements[0] switch { ReturnStatementSyntax r=>r.Expression, ExpressionStatementSyntax x=>x.Expression, _=>null };
        if (e is not InvocationExpressionSyntax call || m.MethodKind is not (MethodKind.Ordinary or MethodKind.LocalFunction)) return null;
        var given=call.ArgumentList.Arguments;
        if (given.Count!=m.Parameters.Length || call.Expression.DescendantNodesAndSelf().Any(n=>n is InvocationExpressionSyntax or ObjectCreationExpressionSyntax)) return null;
        for (int i=0;i<given.Count;i++) if (given[i].Expression is not IdentifierNameSyntax id || id.Identifier.ValueText!=m.Parameters[i].Name) return null;
        return Regex.Replace(call.Expression.ToString(),@"\s+"," ");
    }

    static void Walk(IOperation top,string owner,bool release)
    {
        if (top==null) return;
        var stack=new Stack<(IOperation op,string owner)>();
        stack.Push((top,owner));
        while (stack.Count>0)
        {
            var (op,at)=stack.Pop();
            if (op is ILocalFunctionOperation inner) at=Key(inner.Symbol) ?? at;
            foreach (var child in op.ChildOperations) stack.Push((child,at));
            void Use(ISymbol s)
            {
                if (Key(s) is not string k || k==at) return;
                if (at==null) { if (members.TryGetValue(k,out var m)) m.Root=true; return; }
                var to=uses.GetOrAdd(k,_=>new());
                to.AddOrUpdate(at,release,(_,was)=>was||release);
            }
            switch (op)
            {
                // Windows calls what only its own libraries know. Every name in there counts as used.
                case IInvalidOperation: foreach (var n in op.Syntax.DescendantNodesAndSelf().OfType<SimpleNameSyntax>()) reflected.TryAdd(n.Identifier.ValueText,0); break;
                case IInvocationOperation x: Use(x.TargetMethod); Call(x.TargetMethod,x.Arguments,op); Reflected(x); break;
                case IObjectCreationOperation x: Use(x.Constructor); if (x.Constructor!=null) Call(x.Constructor,x.Arguments,op); break;
                case IMethodReferenceOperation x: Use(x.Method); if (Key(x.Method) is string g) groups.TryAdd(g,0); break;
                case IFieldReferenceOperation x: if (Written(op)) Wrote(x.Field,at); else Use(x.Field); break;
                case IPropertyReferenceOperation x: if (Written(op) && Auto(x.Property)) Wrote(x.Property,at); else Use(x.Property); break;
                case IEventReferenceOperation x: Use(x.Event); break;
                case IBinaryOperation x: Use(x.OperatorMethod); break;
                case IUnaryOperation x: Use(x.OperatorMethod); break;
                case ICompoundAssignmentOperation x: Use(x.OperatorMethod); break;
                case IIncrementOrDecrementOperation x: Use(x.OperatorMethod); break;
                case IConversionOperation x:
                    Use(x.OperatorMethod);
                    if (x.Type is INamedTypeSymbol { TypeKind:TypeKind.Enum } to && x.Operand.Type?.TypeKind!=TypeKind.Enum && !x.Operand.ConstantValue.HasValue && Key(to) is string c) cast.TryAdd(c,0);
                    break;
                case IParameterReferenceOperation x:
                    if (Source(x.Parameter.ContainingSymbol) is IMethodSymbol m2 && Key(m2) is string pk && !Dropped(op)) read.TryAdd(pk+"#"+x.Parameter.Ordinal,0);
                    break;
                case ITypeOfOperation x: Loose(x.TypeOperand); break;
                case IForEachLoopOperation x when op.SemanticModel.GetForEachStatementInfo((CommonForEachStatementSyntax)op.Syntax) is var f: Use(f.GetEnumeratorMethod); Use(f.MoveNextMethod); Use(f.CurrentProperty); Use(f.DisposeMethod); break;
                case IDeconstructionAssignmentOperation x when op.Syntax is AssignmentExpressionSyntax d: Take(op.SemanticModel.GetDeconstructionInfo(d)); break;
                case IRecursivePatternOperation x: Use(x.DeconstructSymbol); break;
                case IPropertySubpatternOperation: break;
                case IUsingOperation or IUsingDeclarationOperation: break;
                case IWithOperation x: Use(x.CloneMethod); break;
            }
            void Take(DeconstructionInfo info) { Use(info.Method); foreach (var n in info.Nested) Take(n); }
        }
    }

    static readonly ConcurrentDictionary<string,ConcurrentDictionary<string,bool>> uses=new();
    static readonly ConcurrentDictionary<string,byte> groups=new(), read=new();

    // Data read or written whole: by name from a file, or byte by byte for the graphics card.
    static void Loose(ITypeSymbol t)
    {
        if (t is INamedTypeSymbol { TypeKind:TypeKind.Enum } && Key(t) is string e) cast.TryAdd(e,0);
    }
    static void Whole(ITypeSymbol t,bool json=false)
    {
        if (t is IArrayTypeSymbol a) t=a.ElementType;
        if (t is INamedTypeSymbol n && n.TypeArguments.Length>0) foreach (var x in n.TypeArguments) Whole(x,json);
        if (!json && !t.IsValueType || Key(t) is not string k || !plain.TryAdd(k,0) || t.TypeKind==TypeKind.Enum) return;
        foreach (var f in t.GetMembers().OfType<IFieldSymbol>()) if (!f.IsStatic) Whole(f.Type,json);
    }
    static void Reflected(IInvocationOperation x)
    {
        var owner=x.TargetMethod.ContainingType?.Name;
        if (owner=="Enum") { foreach (var a in x.TargetMethod.TypeArguments) Loose(a); return; }
        bool outside=x.TargetMethod.Locations.All(l=>!l.IsInSource);
        // Vertices and instances go to the card as they lie in memory.
        for (int i=0;i<x.TargetMethod.TypeArguments.Length;i++)
            if (x.TargetMethod.TypeParameters[i].HasUnmanagedTypeConstraint || x.TargetMethod.TypeParameters[i].HasValueTypeConstraint) Whole(x.TargetMethod.TypeArguments[i]);
        if (outside && (owner=="JsonUtility" || owner is not ("List" or "Dictionary" or "HashSet" or "Enumerable" or "Array" or "Queue" or "Stack")))
            foreach (var a in x.TargetMethod.TypeArguments.Concat(x.TargetMethod.ContainingType.TypeArguments))
                if (owner=="JsonUtility" || a.IsUnmanagedType) Whole(a,owner=="JsonUtility");
        if (outside && owner=="JsonUtility") foreach (var a in x.Arguments) Whole((a.Value as IConversionOperation)?.Operand.Type ?? a.Value.Type,true);
        if (outside) foreach (var a in x.Arguments)
            if (a.Value.ConstantValue is { HasValue:true, Value:string s } && x.TargetMethod.Name is "GetMethod" or "GetField" or "GetProperty" or "GetMember" or "GetNestedType" or "Invoke" or "InvokeRepeating" or "SendMessage" or "StartCoroutine" or "InvokeMember" or "GetConstructor")
                if (a.Value.ConstantValue.Value is string text) reflected.TryAdd(text,0);
    }
    static readonly ConcurrentDictionary<string,byte> reflected=new();

    static bool Auto(IPropertySymbol p) => p.ContainingType.GetMembers().OfType<IFieldSymbol>().Any(f=>SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol,p));
    static void Wrote(ISymbol s,string at) { if (Key(s) is string k && at!=null) writes.GetOrAdd(k,_=>new()).TryAdd(at,0); }
    static readonly ConcurrentDictionary<string,ConcurrentDictionary<string,byte>> writes=new();

    // Only stored to here. The value isn't asked for.
    static bool Written(IOperation op)
    {
        var up=op.Parent;
        while (up is ITupleOperation) { op=up; up=op.Parent; }
        return up switch
        {
            ISimpleAssignmentOperation a=>a.Target==op,
            IDeconstructionAssignmentOperation d=>d.Target==op,
            ICompoundAssignmentOperation c=>c.Target==op && c.Parent is IExpressionStatementOperation,
            ICoalesceAssignmentOperation=>false,
            IIncrementOrDecrementOperation i=>i.Parent is IExpressionStatementOperation or IForLoopOperation,
            IArgumentOperation { Parameter.RefKind:RefKind.Out }=>true,
            // A field of a struct: storing to a.b.c doesn't read b.
            IFieldReferenceOperation f=>f.Instance==op && op.Type?.IsValueType==true && Written(f),
            _=>false
        };
    }
    // `_=x;` and handing itself on to the same method don't count as reading.
    static bool Dropped(IOperation op) =>
        op.Parent is ISimpleAssignmentOperation { Target:IDiscardOperation } || Written(op) && ((IParameterReferenceOperation)op).Parameter.RefKind is RefKind.None ||
        op.Parent is IArgumentOperation { Parent:IInvocationOperation call } arg && Key(call.TargetMethod)==Key(((IParameterReferenceOperation)op).Parameter.ContainingSymbol) &&
            arg.Parameter?.Ordinal==((IParameterReferenceOperation)op).Parameter.Ordinal;

    static string EnumName(IOperation v) => v.Type is INamedTypeSymbol { TypeKind:TypeKind.Enum } t && v.ConstantValue.Value is {} x ?
        t.GetMembers().OfType<IFieldSymbol>().FirstOrDefault(f=>f.HasConstantValue && Equals(f.ConstantValue,x)) is {} f ? t.Name+"."+f.Name : null : null;

    static void Call(IMethodSymbol to,System.Collections.Immutable.ImmutableArray<IArgumentOperation> args,IOperation op)
    {
        if (Key(to) is not string k) return;
        int shift=to.ReducedFrom!=null ? 1 : 0;
        var given=new string[to.Parameters.Length+shift];
        foreach (var a in args)
        {
            if (a.Parameter==null || a.ArgumentKind==ArgumentKind.ParamArray) continue;
            var v=a.Value; while (v is IConversionOperation c && !c.ConstantValue.HasValue) v=c.Operand;
            given[a.Parameter.Ordinal+shift]=v.ConstantValue.HasValue ? (EnumName(v) ?? v.ConstantValue.Value switch { null=>"null", string s=>"\""+s+"\"", bool b=>b ? "true" : "false", var o=>Convert.ToString(o,System.Globalization.CultureInfo.InvariantCulture) }) :
                v is IDefaultValueOperation ? "default" : a.ArgumentKind==ArgumentKind.DefaultValue ? "default" : null;
            if (a.ArgumentKind==ArgumentKind.DefaultValue) given[a.Parameter.Ordinal+shift]+=" (left out)";
        }
        calls.GetOrAdd(k,_=>new()).TryAdd(op.Syntax.SyntaxTree.FilePath+":"+op.Syntax.SpanStart,given);
    }
    static readonly ConcurrentDictionary<string,ConcurrentDictionary<string,string[]>> calls=new();

    static IEnumerable<(string kind,string key,string file,int line,int lines,string note)> Report()
    {
        // From every start, along the uses.
        HashSet<string> Alive(bool release)
        {
            var next=new Dictionary<string,List<string>>();
            void Edge(string a,string b) { if (!next.TryGetValue(a,out var l)) next[a]=l=new(); l.Add(b); }
            foreach (var (to,froms) in uses) foreach (var (from,r) in froms) if (!release || r) Edge(from,to);
            foreach (var (from,tos) in replaced) foreach (var (to,r) in tos) if (!release || r) Edge(from,to);
            var alive=new HashSet<string>(members.Where(m=>(!release || m.Value.Release) && (m.Value.Root || m.Value.Kind is "type" ||
                reflected.ContainsKey(m.Value.Name.Split('(')[0].Split('.').Last()))).Select(m=>m.Key));
            var queue=new Queue<string>(alive);
            while (queue.Count>0) if (next.TryGetValue(queue.Dequeue(),out var l)) foreach (var x in l) if (alive.Add(x)) queue.Enqueue(x);
            return alive;
        }
        var alive=Alive(false); var played=Alive(true);
        // A member written once for each platform is one member.
        foreach (var twin in members.Where(m=>m.Value.Kind is "method" or "property" or "field").GroupBy(m=>m.Value.Name).Where(g=>g.Count()>1))
            foreach (var set in new[]{ alive,played }) if (twin.Any(m=>set.Contains(m.Key))) set.UnionWith(twin.Select(m=>m.Key));
        var types=members.Where(m=>m.Value.Kind=="type").ToLookup(m=>m.Value.Type,m=>m.Key);
        bool Data(Member m) => m.Type!=null && types[m.Type].Any(plain.ContainsKey);
        bool Cast(Member m) => m.Type!=null && types[m.Type].Any(cast.ContainsKey);
        // The same signature written once more for another kind of build shares its parameters.
        var twins=members.Where(x=>x.Value.Params!=null).ToLookup(x=>x.Value.Name,x=>x.Key);
        var said=typesUsed.Keys.Select(x=>x.Split('@')).ToLookup(x=>x[0],x=>x[1]);
        foreach (var (key,m) in members.OrderBy(m=>m.Value.File).ThenBy(m=>m.Value.Line))
        {
            (string,string,string,int,int,string) Row(string kind,string name,string note,int lines=0) => (kind,name,m.File,m.Line,lines,note);
            bool live=alive.Contains(key);
            if (m.Kind=="type")
            {
                if (!said[m.Type].Any(x=>x!=m.Type) && !members.Values.Any(x=>x.Type==m.Type && x.Kind!="type" && alive.Contains(x.File+":"+0)) &&
                    !members.Any(x=>x.Value.Type==m.Type && x.Value.Kind!="type" && alive.Contains(x.Key)))
                    yield return Row("type",m.Name,"",m.Lines);
                continue;
            }
            if (m.Kind=="enum")
            {
                if (!live && !m.Zero) yield return Row(Cast(m) ? "enum by number" : "enum",m.Name,"",1);
                continue;
            }
            if (!live)
            {
                if (Data(m) && m.Kind=="field") continue;
                bool written=writes.ContainsKey(key);
                string by=uses.TryGetValue(key,out var from) ? "only used by unused "+string.Join(", ",from.Keys.Where(members.ContainsKey).Select(k=>members[k].Name).Take(3)) : "";
                if (m.Kind is "field" or "property" && written) yield return Row("write-only",m.Name,"stored in "+string.Join(", ",writes[key].Keys.Where(members.ContainsKey).Select(k=>members[k].File.Split('/').Last()+":"+members[k].Line).Distinct().Take(4)),m.Lines);
                else yield return Row("dead",m.Name,by,m.Lines);
                continue;
            }
            if (m.Release && !played.Contains(key) && !m.File.Contains("/Editor/") && !(Data(m) && m.Kind=="field")) yield return Row("checks only",m.Name,"",m.Lines);
            if (m.Params==null) continue;
            if (!m.Fixed && !groups.ContainsKey(key))
            {
                var at=calls.TryGetValue(key,out var c) ? c.Values.ToList() : new();
                for (int i=0;i<m.Params.Length;i++)
                {
                    if (!twins[m.Name].Any(k=>read.ContainsKey(k+"#"+i))) { yield return Row("parameter",m.Name+" "+m.Params[i],""); continue; }
                    if (at.Count==0) continue;
                    var given=at.Select(x=>i<x.Length ? x[i] : null).ToList();
                    if (given.Any(x=>x==null)) continue;
                    var same=given.Select(x=>x.Replace(" (left out)","")).Distinct().ToList();
                    if (same.Count==1) yield return Row("same value",m.Name+" "+m.Params[i],$"always {same[0]}, {at.Count} call{(at.Count==1 ? "" : "s")}{(given.All(x=>x.EndsWith("(left out)")) ? ", never given" : "")}");
                }
            }
            if (m.Forwards!=null && !m.Fixed && !m.Root && !groups.ContainsKey(key) && m.Type!="FieldChecks") yield return Row("forwards",m.Name,$"=> {m.Forwards}(…), {(uses.TryGetValue(key,out var u) ? u.Count : 0)} users",m.Lines);
        }
        foreach (var (key,u) in usings.OrderBy(x=>x.Key)) if (u.needless>=u.seen) yield return ("using",key[..key.LastIndexOf(':')]+" "+u.text,key[..key.LastIndexOf(':')],u.line,1,"");
    }
}
