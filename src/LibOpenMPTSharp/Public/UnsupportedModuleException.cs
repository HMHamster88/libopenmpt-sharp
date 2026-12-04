using System;

namespace LibOpenMPT;

/// <summary>
/// Thrown when <see cref="Module"/> cannot load a file, either because its
/// format or container is not supported or because the module data is
/// malformed or truncated.
/// </summary>
public sealed class UnsupportedModuleException : Exception
{
    /// <summary>Initializes a new instance with the specified message.</summary>
    /// <param name="message">Description of why the module could not be loaded.</param>
    public UnsupportedModuleException(string message) : base(message)
    {
    }
}
