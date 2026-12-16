#nullable enable

using System.Collections.Frozen;

namespace Charon.Console;

public interface IArgumentProcessor
{
    FrozenDictionary<string, Type> Handlers { get; }
}
