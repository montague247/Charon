using System.Collections.Immutable;
using Charon.Console;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Charon.Core.Tests.Console;

public sealed class ConsoleArgumentSourceGeneratorTests
{
    [Fact]
    public void Generator_GeneratesPostInitializationOutput_ArgumentProcessorAttribute()
    {
        const string userSource = """
            namespace TestApp;
            public class Dummy {}
            """;

        var (diagnostics, outputFiles, _) = RunGenerator(userSource);

        Assert.Empty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        var attrFile = Assert.Single(outputFiles, f => f.HintName == "ArgumentProcessorAttribute.g.cs");
        Assert.DoesNotContain(outputFiles, f => f.HintName == "ArgumentHandlerAttribute.g.cs");
        Assert.DoesNotContain(outputFiles, f => f.HintName == "IArgumentHandler.g.cs");
        Assert.DoesNotContain(outputFiles, f => f.HintName == "IGlobalOptions.g.cs");
        Assert.Contains("[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false, Inherited = false)]", attrFile.SourceText);
        Assert.Contains("public sealed class ArgumentProcessorAttribute : Attribute", attrFile.SourceText);
        Assert.Contains("public string? Application { get; }", attrFile.SourceText);
        Assert.Contains("public string Name { get; } = \"ArgumentProcessor\";", attrFile.SourceText);
        Assert.Contains("public bool CaseSensitive { get; set; }", attrFile.SourceText);
        Assert.Contains("public bool AllowUnknownArguments { get; set; }", attrFile.SourceText);
    }

    [Fact]
    public void Generator_GeneratesSampleMethod_ForAssemblyWithAttribute()
    {
        const string userSource = """
            using Charon.Console;

            [assembly: ArgumentProcessorAttribute]
            """;

        var (diagnostics, outputFiles, compilation) = RunGenerator(userSource);

        Assert.Empty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Contains(outputFiles, f => f.HintName == "ArgumentProcessorAttribute.g.cs");
        Assert.Single(outputFiles, f => f.HintName == "IArgumentProcessor.g.cs");
        var handlerAttrFile = Assert.Single(outputFiles, f => f.HintName == "ArgumentHandlerAttribute.g.cs");
        Assert.Contains("public sealed class ArgumentHandlerAttribute(string? name, string description) : Attribute", handlerAttrFile.SourceText);
        Assert.Single(outputFiles, f => f.HintName == "IArgumentHandler.g.cs");
        Assert.Single(outputFiles, f => f.HintName == "IGlobalOptions.g.cs");
        Assert.Contains(outputFiles, f => f.HintName == "TestApp.ArgumentProcessor.g.cs");

        var generatedFile = outputFiles.First(f => f.HintName == "TestApp.ArgumentProcessor.g.cs");
        Assert.Contains("namespace TestApp;", generatedFile.SourceText);
        Assert.Contains("public partial class ArgumentProcessor : global::Charon.Console.IArgumentProcessor", generatedFile.SourceText);
        Assert.Contains("public global::System.Collections.Frozen.FrozenDictionary<string, global::System.Type> Handlers { get; }", generatedFile.SourceText);
    }

    [Fact]
    public void Generator_GeneratesProcessor_UsesProjectNamespace()
    {
        const string userSource = """
            using Charon.Console;

            [assembly: ArgumentProcessor]
            """;

        var (diagnostics, outputFiles, compilation) = RunGeneratorWithAssemblyName("Charon.Cli", userSource);

        Assert.Empty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Contains(outputFiles, f => f.HintName == "Charon.Cli.ArgumentProcessor.g.cs");

        var generatedFile = outputFiles.First(f => f.HintName == "Charon.Cli.ArgumentProcessor.g.cs");
        Assert.Contains("namespace Charon.Cli;", generatedFile.SourceText);
    }

    [Fact]
    public void Generator_GeneratesProcessor_ForAttributeWithoutAttributeSuffix()
    {
        const string userSource = """
            using Charon.Console;

            [assembly: ArgumentProcessor]
            """;

        var (diagnostics, outputFiles, compilation) = RunGenerator(userSource);

        Assert.Empty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Contains(outputFiles, f => f.HintName == "TestApp.ArgumentProcessor.g.cs");

        var generatedFile = outputFiles.First(f => f.HintName == "TestApp.ArgumentProcessor.g.cs");
        Assert.Contains("public partial class ArgumentProcessor : global::Charon.Console.IArgumentProcessor", generatedFile.SourceText);
        Assert.Contains("public global::System.Collections.Frozen.FrozenDictionary<string, global::System.Type> Handlers { get; }", generatedFile.SourceText);
    }

    [Fact]
    public void Generator_GeneratesProcessor_ForCustomName()
    {
        const string userSource = """
            using Charon.Console;

            [assembly: ArgumentProcessor("CLI Parser", "CliArguments")]
            """;

        var (diagnostics, outputFiles, compilation) = RunGenerator(userSource);

        Assert.Empty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Contains(outputFiles, f => f.HintName == "TestApp.CliArguments.g.cs");

        var generatedFile = outputFiles.First(f => f.HintName == "TestApp.CliArguments.g.cs");
        Assert.Contains("namespace TestApp;", generatedFile.SourceText);
        Assert.Contains("public partial class CliArguments : global::Charon.Console.IArgumentProcessor", generatedFile.SourceText);
        Assert.Contains("public global::System.Collections.Frozen.FrozenDictionary<string, global::System.Type> Handlers { get; }", generatedFile.SourceText);
    }

    [Fact]
    public void Generator_GeneratesProcessor_ForFullyQualifiedAttribute()
    {
        const string userSource = """
            [assembly: Charon.Console.ArgumentProcessorAttribute("CLI Parser", "FullyQualifiedArgs", CaseSensitive = true)]
            """;

        var (diagnostics, outputFiles, compilation) = RunGenerator(userSource);

        Assert.Empty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Contains(outputFiles, f => f.HintName == "TestApp.FullyQualifiedArgs.g.cs");

        var generatedFile = outputFiles.First(f => f.HintName == "TestApp.FullyQualifiedArgs.g.cs");
        Assert.Contains("public partial class FullyQualifiedArgs : global::Charon.Console.IArgumentProcessor", generatedFile.SourceText);
        Assert.Contains("public global::System.Collections.Frozen.FrozenDictionary<string, global::System.Type> Handlers { get; }", generatedFile.SourceText);
    }

    [Fact]
    public void Generator_GeneratesProcessor_ForGlobalNamespaceWhenAssemblyNameIsNull()
    {
        const string userSource = """
            using Charon.Console;

            [assembly: ArgumentProcessor("CLI Parser", "GlobalArgumentProcessor")]
            """;

        var (diagnostics, outputFiles, compilation) = RunGeneratorWithAssemblyName(null, userSource);

        Assert.Empty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Contains(outputFiles, f => f.HintName == "GlobalArgumentProcessor.g.cs");

        var generatedFile = outputFiles.First(f => f.HintName == "GlobalArgumentProcessor.g.cs");
        Assert.DoesNotContain("namespace ", generatedFile.SourceText);
        Assert.Contains("public partial class GlobalArgumentProcessor : global::Charon.Console.IArgumentProcessor", generatedFile.SourceText);
        Assert.Contains("public global::System.Collections.Frozen.FrozenDictionary<string, global::System.Type> Handlers { get; }", generatedFile.SourceText);
    }

    [Fact]
    public void Generator_MergesWithPartialClassDeclaration()
    {
        const string file1 = """
            using Charon.Console;

            [assembly: ArgumentProcessor("CLI Parser", "SplitHandler")]

            namespace TestApp;

            public partial class SplitHandler
            {
                public static void PartOne() {}
            }
            """;

        const string file2 = """
            namespace TestApp;

            public partial class SplitHandler
            {
                public int PartTwo() => Handlers.Count;
            }
            """;

        var (diagnostics, outputFiles, compilation) = RunGenerator(file1, file2);

        Assert.Empty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Single(outputFiles, f => f.HintName == "TestApp.SplitHandler.g.cs");
    }

    [Fact]
    public void Generator_IgnoresAssemblyWithoutAttribute()
    {
        const string userSource = """
            namespace TestApp;

            public static partial class NoAttributeClass
            {
            }
            """;

        var (diagnostics, outputFiles, _) = RunGenerator(userSource);

        Assert.Empty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.DoesNotContain(outputFiles, f => f.HintName == "TestApp.NoAttributeClass.g.cs");
        Assert.DoesNotContain(outputFiles, f => f.HintName == "IArgumentProcessor.g.cs");
    }

    [Fact]
    public void Generator_IgnoresAssemblyWithUnrelatedAttribute()
    {
        const string userSource = """
            using System.Reflection;

            [assembly: AssemblyDescription("Unrelated")]

            namespace TestApp;

            public static partial class UnrelatedAttributeClass
            {
            }
            """;

        var (diagnostics, outputFiles, _) = RunGenerator(userSource);

        Assert.Empty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.DoesNotContain(outputFiles, f => f.HintName == "TestApp.UnrelatedAttributeClass.g.cs");
        Assert.DoesNotContain(outputFiles, f => f.HintName == "IArgumentProcessor.g.cs");
    }

    [Fact]
    public void Generator_PopulatesHandlersDictionary_ForTypesWithArgumentHandlerAttribute()
    {
        const string userSource = """
            using Charon.Console;

            [assembly: ArgumentProcessor]

            namespace Other
            {
                [global::System.AttributeUsage(global::System.AttributeTargets.Class)]
                public sealed class ArgumentHandlerAttribute(string? name, string description) : global::System.Attribute
                {
                    public string? Name { get; } = name;
                    public string Description { get; } = description;
                }
            }

            namespace TestApp
            {
                [ArgumentHandler("run", "Run command")]
                public sealed class RunHandler
                {
                }

                [ArgumentHandlerAttribute("build", "Build command")]
                public sealed class BuildHandler
                {
                }

                [ArgumentHandler(null, "Default command")]
                public sealed class DefaultHandler
                {
                }

                [ArgumentHandler(description: "Named arg command", name: "named")]
                public sealed class NamedHandler
                {
                }

                [Charon.Console.ArgumentHandler("fq", "Fully qualified")]
                public sealed class FullyQualifiedHandler
                {
                }

                [Other.ArgumentHandler("ignored", "Unrelated attribute")]
                public sealed class IgnoredHandler
                {
                }

                public sealed class PlainClass
                {
                }
            }
            """;

        var (diagnostics, outputFiles, compilation) = RunGenerator(userSource);

        Assert.Empty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));

        var generatedFile = Assert.Single(outputFiles, f => f.HintName == "TestApp.ArgumentProcessor.g.cs");
        Assert.Contains("new(\"\", typeof(global::TestApp.DefaultHandler))", generatedFile.SourceText);
        Assert.Contains("new(\"build\", typeof(global::TestApp.BuildHandler))", generatedFile.SourceText);
        Assert.Contains("new(\"fq\", typeof(global::TestApp.FullyQualifiedHandler))", generatedFile.SourceText);
        Assert.Contains("new(\"named\", typeof(global::TestApp.NamedHandler))", generatedFile.SourceText);
        Assert.Contains("new(\"run\", typeof(global::TestApp.RunHandler))", generatedFile.SourceText);
        Assert.DoesNotContain("IgnoredHandler", generatedFile.SourceText);
        Assert.DoesNotContain("PlainClass", generatedFile.SourceText);
    }

    [Fact]
    public void Generator_UsesEmptyHandlersDictionary_WhenNoHandlersExist()
    {
        const string userSource = """
            using Charon.Console;

            [assembly: ArgumentProcessor]

            namespace TestApp;

            public sealed class NotAHandler
            {
            }
            """;

        var (diagnostics, outputFiles, compilation) = RunGenerator(userSource);

        Assert.Empty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));

        var generatedFile = Assert.Single(outputFiles, f => f.HintName == "TestApp.ArgumentProcessor.g.cs");
        Assert.Contains("= global::System.Collections.Frozen.FrozenDictionary<string, global::System.Type>.Empty;", generatedFile.SourceText);
    }

    private static (ImmutableArray<Diagnostic> Diagnostics, ImmutableArray<(string HintName, string SourceText)> OutputFiles, Compilation OutputCompilation) RunGenerator(params string[] sources)
        => RunGeneratorWithAssemblyName("TestApp", sources);

    private static (ImmutableArray<Diagnostic> Diagnostics, ImmutableArray<(string HintName, string SourceText)> OutputFiles, Compilation OutputCompilation) RunGeneratorWithAssemblyName(string? assemblyName, params string[] sources)
    {
        var syntaxTrees = sources.Select(s => CSharpSyntaxTree.ParseText(s)).ToArray();
        var assemblies = global::System.AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrWhiteSpace(a.Location))
            .ToHashSet();

        assemblies.Add(typeof(object).Assembly);
        assemblies.Add(typeof(global::System.Console).Assembly);
        assemblies.Add(typeof(ConsoleArgumentSourceGenerator).Assembly);

        var references = assemblies
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .Cast<MetadataReference>()
            .ToArray();

        var compilation = CSharpCompilation.Create(
            assemblyName,
            syntaxTrees,
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var generator = new ConsoleArgumentSourceGenerator();
        GeneratorDriver driver = CSharpGeneratorDriver.Create(generator);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);

        var runResult = driver.GetRunResult();
        var generatedFiles = runResult.GeneratedTrees
            .Select(t => (
                HintName: global::System.IO.Path.GetFileName(t.FilePath),
                SourceText: t.GetText().ToString()))
            .ToImmutableArray();

        return (diagnostics, generatedFiles, outputCompilation);
    }
}
