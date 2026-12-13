using System.Reflection;
using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Common;

namespace BuildingHub.Architecture.Tests;

/// <summary>Every error code the domain can return is published in <see cref="ErrorCodes"/>, so the client can
/// localize it (docs/api/README.md).</summary>
public sealed class ErrorCodeTests
{
    [Fact]
    public void Domain_error_codes_are_published_in_the_contracts()
    {
        var published = typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
        var domain = typeof(DomainError).Assembly.GetTypes()
            .Where(t => t.IsAbstract && t.IsSealed && (t.Name.EndsWith("Errors", StringComparison.Ordinal) || t.Name == "TextRules"))
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => $"{f.DeclaringType!.Name}.{f.Name} = {f.GetRawConstantValue()}")
            .ToList();

        Assert.NotEmpty(domain);
        Assert.DoesNotContain(domain, d => !published.Contains(d[(d.IndexOf("= ", StringComparison.Ordinal) + 2)..]));
    }
}
