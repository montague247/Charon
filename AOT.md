Ran list C# files in Charon.Cli and dependencies
Ran run Charon.Cli build with PublishAot=true
Ran check Charon.Core with AOT analyzer
Ran check Charon.Dojo with AOT analyzer
Ran check Charon.Cli with AOT and Trim analyzers
Ran search reflection and dynamic patterns in Charon.Cli dependencies
Ran search AOT-incompatible patterns excluding obj and bin
Analyzed Program.cs:L1-6
Analyzed SampleArgumentHandler.cs:L1-6
Analyzed DojoRunner.cs:L1-113
Analyzed AssemblyNamespaceDojoAttributeProcessor.cs:L1-15
Analyzed AssemblySecurityDojoAttributeProcessor.cs:L1-128
Analyzed JsonExtensions.cs:L1-60
Analyzed TypeExtensions.cs:L1-105
Analyzed SecureEncrypt.cs:L1-92
Analyzed SecureEncryptConfiguration.cs:L1-39
Analyzed TypeName.cs:L1-188
Analyzed EnumExtensions.cs:L1-33
Analyzed ObjectListJsonConverter.cs:L1-28
Analyzed SecureEntryptStageConfiguration.cs:L1-7
Ran check Serilog NuGet packages for AOT metadata
Analyzed Charon.Core.csproj:L1-14
Ran run AOT and Trim analyzers on Charon.Core
Ran run AOT and Trim analyzers on Charon.Dojo
Ran check Charon.Core with PublishAot=true
Ran check Charon.Dojo with PublishAot=true
Ran check EnableAotAnalyzer targets in .NET SDK
Analyzed Microsoft.NET.Sdk.Analyzers.targets:L80-140
Ran run AOT and Trim analyzers on Charon.Core
Ran run AOT and Trim analyzers on Charon.Dojo
Ran run AOT and Trim analyzers on Charon.Cli
Analyzed output.txt:L1-65
Analyzed output.txt:L45-84
Ran check Serilog target frameworks
Ran check Serilog nuspec metadata
Ran check IsTrimmable and IsAotCompatible in Serilog assemblies

Checked `Charon.Cli` and its dependency graph (`Charon.Dojo`, `Charon.Core`, `Charon.Generator`, `Charon.Console.Generator`, and NuGet packages) using the .NET AOT/Trim/SingleFile analyzers (`IsAotCompatible`, `IsTrimmable`, `EnableAotAnalyzer`, `EnableTrimAnalyzer`, `EnableSingleFileAnalyzer`) and source inspection.

### 1. MSBuild / Project Configuration
- **Command-line `-p:PublishAot=true` breaks analyzer references (`NETSDK1207`)**: Passing `-p:PublishAot=true` globally applies it to the `netstandard2.0` analyzer `ProjectReference`s in [Charon.Cli.csproj](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Cli/Charon.Cli.csproj#L19-L20), failing the build on [Charon.Generator.csproj](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Generator/Charon.Generator.csproj) and [Charon.Console.Generator.csproj](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Console.Generator/Charon.Console.Generator.csproj).
  - **Fix**: Set `<PublishAot>true</PublishAot>` inside `Charon.Cli.csproj` only, and set `<IsAotCompatible>true</IsAotCompatible>` inside `Charon.Core.csproj` and `Charon.Dojo.csproj` (instead of passing them globally on the CLI).

### 2. `Charon.Cli` & Generated Code (`Charon.Console.Generator`)
- **Currently 0 AOT/trim warnings** in [Charon.Cli](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Cli/Charon.Cli.csproj) and the generated [Charon.Cli.ArgumentProcessor.Sample.g.cs](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Cli/obj/Generated/Charon.Console.Generator/Charon.Console.ConsoleArgumentSourceGenerator/Charon.Cli.ArgumentProcessor.Sample.g.cs), because `Handlers` is statically generated with `typeof(...)` entries rather than runtime assembly scanning.
- **Design caveat for upcoming handler instantiation**: If you later instantiate handlers from `Handlers` via `Activator.CreateInstance(type)` (like [ArgumentHandlerFactory.cs](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Console.Generator/Argument/ArgumentHandlerFactory.cs#L30)), NativeAOT trimming can strip parameterless constructors unless the generator emits factory delegates (e.g., `static () => new Handler()`), annotates the dictionary/types with `[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]`, or generates direct instantiation code.

### 3. `Charon.Dojo` (2 analyzer warnings + runtime NativeAOT blockers)
- **`IL3000` & runtime crash in [DojoRunner.cs](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Dojo/DojoRunner.cs#L22-L36)**:
  - `baseAssembly.Location` (line 23) returns `string.Empty` in single-file/NativeAOT apps, causing `Path.GetDirectoryName("")` to return `null` and `Directory.GetFiles(...)` to throw. Replace with `AppContext.BaseDirectory`.
  - `AssemblyName.GetAssemblyName` + `AppDomain.CurrentDomain.Load(name)` (lines 27, 35) assumes loose `.dll` files and dynamic assembly loading, which are not supported in NativeAOT.
- **`IL2026` in [AssemblyNamespaceDojoAttributeProcessor.cs](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Dojo/ProcessorExtensions/AssemblyNamespaceDojoAttributeProcessor.cs#L9)**:
  - `assembly.GetTypes()` uses unannotated reflection and can miss trimmed types.
- **Indirect JSON failure in [SecureEncryptConfiguration.cs](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Dojo/Security/SecureEncryptConfiguration.cs#L14-L34)**:
  - Calls `JsonExtensions.FromFile<SecureEncryptConfiguration>` and `this.ToJson(...)`, which rely on reflection-based `System.Text.Json`.

### 4. `Charon.Core` (23 analyzer warnings)
- **Reflection-based `System.Text.Json` (`IL2026`, `IL3050`, `IL2091`)**:
  - [JsonExtensions.cs](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Core/JsonExtensions.cs#L10-L58):
    - `new JsonStringEnumConverter()` (lines 12, 18) triggers `IL3050` (use `JsonStringEnumConverter<TEnum>` or a `JsonSerializerContext`).
    - `JsonSerializer.Serialize` / `Deserialize` without `JsonTypeInfo` or `JsonSerializerContext` (lines 27, 41, 53) triggers `IL2026` and `IL3050` and will throw at runtime under NativeAOT.
    - `Activator.CreateInstance<T>()` (lines 55, 57) triggers `IL2091` because `T` lacks `[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]` (or a `new()` constraint).
  - [ObjectListJsonConverter.cs](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Core/Json/ObjectListJsonConverter.cs#L11-L25):
    - `JsonSerializer.Deserialize` / `Serialize` (lines 11, 14, 23, 25) trigger `IL2026` and `IL3050`.
- **Assembly scanning & reflection instantiation (`IL2026`, `IL2062`, `IL2070`)**:
  - [SecureEncrypt.cs](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Core/Security/SecureEncrypt.cs#L77-L91): `AppDomain.CurrentDomain.GetAssemblies().SelectMany(s => s.GetTypes())` (`IL2026`, line 81) and `Activator.CreateInstance(type)` (`IL2062`, line 90) break if key retriever implementations/constructors are trimmed or if types are discovered dynamically.
  - [TypeExtensions.cs](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Core/TypeExtensions.cs#L62-L85): `assembly.GetTypes()` (`IL2026`, line 62) and `type.GetInterfaces()` without `DynamicallyAccessedMemberTypes.Interfaces` (`IL2070`, line 85).
  - [TypeName.cs](file:///Users/vwkvvt8/Projects/Charon/src/Charon.Core/TypeName.cs#L170-L175): `AppDomain.CurrentDomain.GetAssemblies().SelectMany(s => s.GetTypes())` (`IL2026`, line 172).

### 5. NuGet Dependencies (`Serilog`)
- `Serilog` `4.4.2` (`net10.0`) includes `IsTrimmable` and `IsAotCompatible` assembly metadata (scalar template logging works under AOT; object destructuring like `{@Obj}` still relies on reflection/annotations).
- `Serilog.Sinks.Console` `6.1.2` and `Serilog.Sinks.Debug` `3.0.1` (`net10.0`) do not carry `IsTrimmable` / `IsAotCompatible` assembly metadata attributes, though configuring them directly in code (`.WriteTo.Console()`, `.WriteTo.Debug()`) avoids reflection-based configuration loading.