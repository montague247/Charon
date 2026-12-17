#nullable enable

using System;
using System.Collections.Frozen;

namespace Charon.Console;

public interface IArgumentProcessor
{
    FrozenDictionary<string, Type> Handlers { get; }
}
