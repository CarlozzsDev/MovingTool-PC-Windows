using System;
using System.IO;

namespace ConfigStudio.Services;

public class PathResolverService
{
    public string Resolve(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
            throw new ArgumentException("Ścieżka nie może być pusta.", nameof(rawPath));

        var expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
        return Path.GetFullPath(expanded);
    }
}