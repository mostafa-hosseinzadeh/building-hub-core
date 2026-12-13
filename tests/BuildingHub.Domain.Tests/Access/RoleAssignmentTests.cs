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

    [Fact]
    public void The_manager_refusal_names_no_field_so_it_is_not_a_validation_error() =>
        Assert.Null(Assert.Single(RoleAssignment.Create(7, Role.Manager, From).Errors).Field);

    [Fact]
    public void Assignments_of_one_role_to_one_user_overlap_when_their_dates_do()
    {
        var first = RoleAssignment.Create(7, Role.Auditor, From, From.AddDays(9)).Value;

        Assert.True(first.Overlaps(RoleAssignment.Create(7, Role.Auditor, From.AddDays(9)).Value));
        Assert.False(first.Overlaps(RoleAssignment.Create(7, Role.Auditor, From.AddDays(10)).Value));
        Assert.False(first.Overlaps(RoleAssignment.Create(7, Role.Administrator, From).Value));
        Assert.False(first.Overlaps(RoleAssignment.Create(8, Role.Auditor, From).Value));
    }

    [Fact]
    public void An_assignment_ends_on_its_last_day_and_never_before_it_starts()
    {
        var assignment = RoleAssignment.Create(7, Role.Auditor, From).Value;

        Assert.Equal("validation.end_before_start", Assert.Single(assignment.End(From.AddDays(-1))).Code);
        Assert.Null(assignment.ToDate);
        Assert.Empty(assignment.End(From));
        Assert.True(assignment.IsActiveOn(From));
        Assert.False(assignment.IsActiveOn(From.AddDays(1)));
    }
}
