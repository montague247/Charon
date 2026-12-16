using System.Collections.Immutable;
using Charon.Generator;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Charon.Console;

[Generator(LanguageNames.CSharp)]
public sealed class ConsoleArgumentSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterPostInitializationOutput(ctx =>
        {
            ctx.AddSource($"{nameof(Templates.ArgumentProcessorAttribute)}.g.cs", Templates.ArgumentProcessorAttribute);
        });

        var classModelProvider = context.CompilationProvider
            .Combine(context.AnalyzerConfigOptionsProvider)
            .Select(static (tuple, _) => GetClassModel(tuple.Left, tuple.Right));

        var handlersProvider = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is TypeDeclarationSyntax { AttributeLists.Count: > 0 },
                transform: static (ctx, ct) => GetHandlerModel(ctx, ct))
            .Where(static handler => handler is not null)
            .Select(static (handler, _) => handler!)
            .Collect();

        context.RegisterSourceOutput(classModelProvider.Combine(handlersProvider), static (spc, tuple) =>
        {
            var (classModel, handlers) = tuple;
            if (classModel is null)
                return;

            GenerateSource(spc, classModel, handlers);

            spc.AddSource($"{nameof(Templates.IArgumentProcessor)}.g.cs", Templates.IArgumentProcessor);
            spc.AddSource($"{nameof(Templates.ArgumentHandlerAttribute)}.g.cs", Templates.ArgumentHandlerAttribute);
            spc.AddSource($"{nameof(Templates.IArgumentHandler)}.g.cs", Templates.IArgumentHandler);
            spc.AddSource($"{nameof(Templates.IGlobalOptions)}.g.cs", Templates.IGlobalOptions);
        });
    }

    private static ArgumentProcessorModel? GetClassModel(Compilation compilation, AnalyzerConfigOptionsProvider options)
    {
        var attribute = GetArgumentProcessorAttribute(compilation.Assembly);
        if (attribute is null)
            return null;

        var name = "ArgumentProcessor";

        if (attribute.ConstructorArguments.Length >= 2 &&
            attribute.ConstructorArguments[1].Value is string customName &&
            !string.IsNullOrWhiteSpace(customName))
        {
            name = customName;
        }

        string? ns = null;
        if (options.GlobalOptions.TryGetValue("build_property.RootNamespace", out var rootNamespace) &&
            !string.IsNullOrWhiteSpace(rootNamespace))
        {
            ns = rootNamespace;
        }
        else if (!string.IsNullOrWhiteSpace(compilation.AssemblyName))
        {
            ns = compilation.AssemblyName;
        }

        var application = GetApplicationName(attribute, ns, name);

        return new ArgumentProcessorModel(
            name,
            ns,
            "public ",
            string.Empty,
            application
        );
    }

    private static string GetApplicationName(AttributeData attribute, string? ns, string fallbackName)
    {
        if (attribute.ConstructorArguments.Length >= 1 &&
            attribute.ConstructorArguments[0].Value is string customApplication &&
            !string.IsNullOrWhiteSpace(customApplication))
        {
            return customApplication;
        }

        if (!string.IsNullOrWhiteSpace(ns))
        {
            return string.Join(
                " ",
                ns!.Split(['.'], StringSplitOptions.RemoveEmptyEntries)
                    .Select(static part => string.Equals(part, "Cli", StringComparison.OrdinalIgnoreCase) ? "CLI" : part));
        }

        return fallbackName;
    }

    private static AttributeData? GetArgumentProcessorAttribute(IAssemblySymbol assembly)
    {
        foreach (var attribute in assembly.GetAttributes())
        {
            var attrClass = attribute.AttributeClass;

            if (attrClass is null)
                continue;

            if (attrClass.Name == "ArgumentProcessorAttribute" ||
                attrClass.Name == "ArgumentProcessor" ||
                attrClass.ToDisplayString() == "Charon.Console.ArgumentProcessorAttribute")
            {
                return attribute;
            }
        }

        return null;
    }

    private static ArgumentHandlerModel? GetHandlerModel(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        if (context.SemanticModel.GetDeclaredSymbol(context.Node, cancellationToken) is not INamedTypeSymbol typeSymbol)
            return null;

        var attribute = GetArgumentHandlerAttribute(typeSymbol);
        if (attribute is null)
            return null;

        if (!TryGetHandlerName(attribute, context.SemanticModel, cancellationToken, out var handlerName))
            return null;

        var targetType = typeSymbol.IsGenericType && !typeSymbol.IsUnboundGenericType
            ? typeSymbol.ConstructUnboundGenericType()
            : typeSymbol;

        var typeFullName = targetType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        return new ArgumentHandlerModel(handlerName, typeFullName);
    }

    private static AttributeData? GetArgumentHandlerAttribute(INamedTypeSymbol typeSymbol)
    {
        foreach (var attribute in typeSymbol.GetAttributes())
        {
            var attrClass = attribute.AttributeClass;
            if (attrClass is null)
                continue;

            if (attrClass.TypeKind != TypeKind.Error)
            {
                if (attrClass.ToDisplayString() == "Charon.Console.ArgumentHandlerAttribute")
                    return attribute;

                continue;
            }

            if (attrClass.Name is "ArgumentHandlerAttribute" or "ArgumentHandler" &&
                (attrClass.ContainingNamespace is { IsGlobalNamespace: true } ||
                 attrClass.ToDisplayString() is "Charon.Console.ArgumentHandler" or "Charon.Console.ArgumentHandlerAttribute"))
            {
                return attribute;
            }
        }

        return null;
    }

    private static bool TryGetHandlerName(
        AttributeData attribute,
        SemanticModel semanticModel,
        CancellationToken cancellationToken,
        out string handlerName)
    {
        if (attribute.ConstructorArguments.Length >= 1 &&
            attribute.ConstructorArguments[0].Kind != TypedConstantKind.Error)
        {
            handlerName = attribute.ConstructorArguments[0].Value as string ?? string.Empty;
            return true;
        }

        if (attribute.ApplicationSyntaxReference?.GetSyntax(cancellationToken) is AttributeSyntax attrSyntax &&
            attrSyntax.ArgumentList is { Arguments.Count: > 0 } argList)
        {
            var nameArg = argList.Arguments.FirstOrDefault(
                              static arg => arg.NameColon?.Name.Identifier.ValueText == "name")
                          ?? argList.Arguments.FirstOrDefault(
                              static arg => arg.NameEquals is null && arg.NameColon is null);

            if (nameArg is not null)
            {
                var constantValue = semanticModel.GetConstantValue(nameArg.Expression, cancellationToken);
                if (constantValue.HasValue)
                {
                    handlerName = constantValue.Value as string ?? string.Empty;
                    return true;
                }
            }
        }

        handlerName = string.Empty;
        return false;
    }

    private static void GenerateSource(
        SourceProductionContext context,
        ArgumentProcessorModel classModel,
        ImmutableArray<ArgumentHandlerModel> handlers)
    {
        var handlersExpression = BuildHandlersExpression(handlers);

        string source = $$""""
{{classModel.Accessibility}}partial class {{classModel.Name}}{{classModel.TypeParameters}} : global::Charon.Console.IArgumentProcessor
{
    public global::System.Collections.Frozen.FrozenDictionary<string, global::System.Type> Handlers { get; } = {{handlersExpression}};
}
"""";

        context.AddSource(classModel, source, ".g.cs");
    }

    private static string BuildHandlersExpression(ImmutableArray<ArgumentHandlerModel> handlers)
    {
        if (handlers.IsDefaultOrEmpty)
            return "global::System.Collections.Frozen.FrozenDictionary<string, global::System.Type>.Empty";

        var entries = handlers
            .Distinct()
            .OrderBy(static h => h.Name, StringComparer.Ordinal)
            .ThenBy(static h => h.TypeName, StringComparer.Ordinal)
            .Select(static h => $"            new({SymbolDisplay.FormatLiteral(h.Name, quote: true)}, typeof({h.TypeName})),");

        return $$"""
global::System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(
        new global::System.Collections.Generic.KeyValuePair<string, global::System.Type>[]
        {
{{string.Join("\n", entries)}}
        })
""";
    }

    private sealed class ArgumentHandlerModel(string name, string typeName) : IEquatable<ArgumentHandlerModel>
    {
        public string Name { get; } = name;

        public string TypeName { get; } = typeName;

        public bool Equals(ArgumentHandlerModel? other)
            => other is not null && Name == other.Name && TypeName == other.TypeName;

        public override bool Equals(object? obj) => Equals(obj as ArgumentHandlerModel);

        public override int GetHashCode()
        {
            unchecked
            {
                return (Name.GetHashCode() * 397) ^ TypeName.GetHashCode();
            }
        }
    }
}
