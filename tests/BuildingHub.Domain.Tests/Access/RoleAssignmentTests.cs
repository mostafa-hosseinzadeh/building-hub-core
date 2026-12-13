using BuildingHub.Domain.Access;

namespace BuildingHub.Domain.Tests.Access;

public sealed class RoleAssignmentTests
{
    private static readonly DateOnly From = new(2026, 3, 21);

    [Theory]
    [InlineData(Role.Administrator)]
    [InlineData(Role.Auditor)]
    public void Administrator_and_auditor_are_assigned(Role role)
    {
        var assignment = RoleAssignment.Create(7, role, From).Value;

        Assert.True(assignment.IsActiveOn(From));
        Assert.False(assignment.IsActiveOn(From.AddDays(-1)));
    }

    [Fact]
    [Trait("AC", "R-0004.AC-4")]
    public void The_manager_role_is_never_assigned_directly() =>
        Assert.Equal("access.use_handover", Assert.Single(RoleAssignment.Create(7, Role.Manager, From).Errors).Code);

    [Theory]
    [InlineData(Role.IncomingManager)]
    [InlineData(Role.PastManager)]
    [InlineData(Role.Owner)]
    [InlineData(Role.Resident)]
    public void Roles_from_terms_and_tenures_are_not_assignable(Role role) =>
        Assert.Equal("access.role_not_assignable", Assert.Single(RoleAssignment.Create(7, role, From).Errors).Code);
}
