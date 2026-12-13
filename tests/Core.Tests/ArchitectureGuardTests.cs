using System.Reflection;
using CrossApp.Core.Domain;

namespace Core.Tests;

public sealed class ArchitectureGuardTests
{
    [Fact]
    public void CoreShouldNotReferenceEfCoreOrAspNetCore()
    {
        Assembly coreAssembly = typeof(Order).Assembly;

        string[] forbiddenPrefixes =
        [
            "Microsoft.EntityFrameworkCore",
            "Microsoft.AspNetCore"
        ];

        var violatingReferences = coreAssembly
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .Where(name => name is not null &&
                           forbiddenPrefixes.Any(prefix =>
                               name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.Empty(violatingReferences);
    }
}
