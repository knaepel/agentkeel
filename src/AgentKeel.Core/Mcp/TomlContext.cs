using Tomlyn.Model;
using Tomlyn.Serialization;

namespace AgentKeel.Core.Mcp;

/// <summary>Source-generated TOML metadata so parsing stays trimming- and NativeAOT-safe.</summary>
[TomlSerializable(typeof(TomlTable))]
internal sealed partial class TomlContext : TomlSerializerContext;
