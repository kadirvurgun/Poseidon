using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UAT5-ACCESS: module/level mapping and the four-eyes publication rule (54.02 Rev4 paragraphs 43-70, 153-169, 187-220; 52.02 Rev3 paragraph 148-151).
[Trait("Requirement", "UAT5-ACCESS")]
public sealed class TenantRolePolicyTests
{
    private static readonly string[] Catalog = ["directory.read", "directory.write", "workspace.search", "notification.read", "notification.manage",
        "hse.ptw.read", "hse.ptw.write", "hse.ptw.approve", "hse.ptw.close", "hse.ptw.gas.record", "hse.simops.review.approve", "hse.risk.read",
        "hse.risk.write", "hse.risk.approve", "hse.risk_template.write", "hse.safety_event.identity.read", "crew.read", "crew.profile.medical.read",
        "daily.noon.read", "daily.noon.write", "daily.noon.review", "membership.read", "membership.manage", "role.draft", "role.publish", "mode.tug",
        "audit.read", "uat.attest", "pilot.gate.decide", "record.purge.approve", "regulatory.review.verdict", "import.reconciliation.sign", "hr.dashboard.read",
        "reporting.run.export", "config.draft", "config.approve"];
    private static Dictionary<string, AccessLevel> Grants(params (string Module, AccessLevel Level)[] levels)
    {
        var grants = TenantRolePolicy.Modules.ToDictionary(m => m, _ => AccessLevel.None);
        foreach (var (m, l) in levels) grants[m] = l;
        return grants;
    }

    [Theory]
    [InlineData("hse.ptw.read", "safety-permit", AccessLevel.View)]
    [InlineData("hse.ptw.write", "safety-permit", AccessLevel.Create)]
    [InlineData("hse.ptw.approve", "safety-permit", AccessLevel.Approve)]
    [InlineData("hse.ptw.close", "safety-permit", AccessLevel.Approve)]
    [InlineData("hse.simops.review.approve", "safety-permit", AccessLevel.Approve)]
    [InlineData("hse.risk.read", "safety-risk", AccessLevel.View)]
    [InlineData("hse.risk_template.write", "safety-risk", AccessLevel.Manage)]
    [InlineData("hse.safety_event.identity.read", "safety-risk", AccessLevel.Manage)]
    [InlineData("crew.profile.medical.read", "personnel", AccessLevel.Manage)]
    [InlineData("daily.noon.review", "operations", AccessLevel.Approve)]
    [InlineData("hr.dashboard.read", "dashboards", AccessLevel.View)]
    [InlineData("notification.manage", "today", AccessLevel.Manage)]
    [InlineData("config.draft", "settings", AccessLevel.Manage)]
    [InlineData("reporting.run.export", "reports", AccessLevel.Create)]
    public void Each_permission_belongs_to_exactly_one_module_and_level(string permission, string module, AccessLevel level) =>
        Assert.Equal((module, level), TenantRolePolicy.Classify(permission));

    [Theory]
    [InlineData("membership.manage")]
    [InlineData("membership.read")]
    [InlineData("role.draft")]
    [InlineData("role.publish")]
    [InlineData("mode.tug")]
    [InlineData("audit.read")]
    [InlineData("uat.attest")]
    [InlineData("pilot.gate.decide")]
    [InlineData("record.purge.approve")]
    [InlineData("regulatory.review.verdict")]
    [InlineData("import.reconciliation.sign")]
    [InlineData("unknown.thing")]
    [InlineData("")]
    public void Identity_administration_release_gates_and_unknown_permissions_are_never_grantable(string permission) =>
        Assert.Null(TenantRolePolicy.Classify(permission));

    [Fact]
    public void Levels_are_cumulative_and_never_leave_their_module()
    {
        var view = TenantRolePolicy.Permissions(Grants(("safety-permit", AccessLevel.View)), Catalog, false);
        Assert.Equal(["hse.ptw.read"], view);
        var create = TenantRolePolicy.Permissions(Grants(("safety-permit", AccessLevel.Create)), Catalog, false);
        Assert.Equal(["hse.ptw.gas.record", "hse.ptw.read", "hse.ptw.write"], create);
        var approve = TenantRolePolicy.Permissions(Grants(("safety-permit", AccessLevel.Approve)), Catalog, false);
        Assert.Superset(create.ToHashSet(), approve.ToHashSet());
        Assert.Contains("hse.ptw.approve", approve); Assert.Contains("hse.simops.review.approve", approve);
        // Nothing outside the module, and never identity administration, even at Manage in every module.
        Assert.All(approve, p => Assert.Equal("safety-permit", TenantRolePolicy.Classify(p)!.Value.Module));
        var everything = TenantRolePolicy.Permissions(TenantRolePolicy.Modules.ToDictionary(m => m, _ => AccessLevel.Manage), Catalog, false);
        Assert.DoesNotContain(everything, p => p.StartsWith("membership.", StringComparison.Ordinal) || p.StartsWith("role.", StringComparison.Ordinal) ||
            p is "audit.read" or "mode.tug" or "uat.attest" or "record.purge.approve" or "regulatory.review.verdict");
    }

    [Fact]
    public void Decision_rights_need_at_least_approve_and_an_automated_role_never_reaches_them()
    {
        foreach (var module in TenantRolePolicy.Modules)
        foreach (var level in new[] { AccessLevel.View, AccessLevel.Create })
            Assert.DoesNotContain(TenantRolePolicy.Permissions(Grants((module, level)), Catalog, false), TenantRolePolicy.IsApproval);
        var automated = TenantRolePolicy.Permissions(TenantRolePolicy.Modules.ToDictionary(m => m, _ => AccessLevel.Manage), Catalog, true);
        Assert.DoesNotContain(automated, TenantRolePolicy.IsApproval);
        Assert.Empty(automated); // Above Create nothing is granted to an automated role.
        var errors = TenantRolePolicy.ValidateGrants(new Dictionary<string, string> { ["safety-permit"] = "Approve" }, true, out _);
        Assert.Equal([TenantRolePolicy.AutomatedLevel], errors["grants.safety-permit"]);
        Assert.Empty(TenantRolePolicy.ValidateGrants(new Dictionary<string, string> { ["safety-permit"] = "Create" }, true, out var ok));
        Assert.Equal(AccessLevel.Create, ok["safety-permit"]);
    }

    [Fact]
    public void Grant_input_is_closed_and_has_one_canonical_form()
    {
        Assert.Equal(["unknown_module"], TenantRolePolicy.ValidateGrants(new Dictionary<string, string> { ["root"] = "Manage" }, false, out _)["grants"]);
        Assert.Equal(["invalid_level"], TenantRolePolicy.ValidateGrants(new Dictionary<string, string> { ["fleet"] = "Owner" }, false, out _)["grants.fleet"]);
        Assert.Equal(["invalid_level"], TenantRolePolicy.ValidateGrants(new Dictionary<string, string> { ["fleet"] = "view" }, false, out _)["grants.fleet"]);
        Assert.Equal(["required"], TenantRolePolicy.ValidateGrants(null, false, out _)["grants"]);
        var grants = Grants(("reports", AccessLevel.View), ("fleet", AccessLevel.Approve));
        var text = TenantRolePolicy.Canonical(grants);
        Assert.Equal("fleet=Approve,reports=View", text);
        Assert.Equal(grants, TenantRolePolicy.Parse(text));
        Assert.Throws<FormatException>(() => TenantRolePolicy.Parse("fleet=Root"));
        Assert.Throws<FormatException>(() => TenantRolePolicy.Parse("nowhere=View"));
        Assert.NotEqual(TenantRolePolicy.ContentHash("CAPTAIN", false, text), TenantRolePolicy.ContentHash("CAPTAIN", true, text));
        Assert.Equal(64, TenantRolePolicy.ContentHash("CAPTAIN", false, text).Length);
    }

    [Theory]
    [InlineData("CAPTAIN", true)]
    [InlineData("SHIP_OFFICER_2", true)]
    [InlineData("AB", false)]
    [InlineData("captain", false)]
    [InlineData("1CAPTAIN", false)]
    [InlineData("CAP-TAIN", false)]
    public void Role_code_follows_the_source_pattern(string code, bool valid) => Assert.Equal(valid, TenantRolePolicy.ValidCode(code));

    [Fact]
    public void Four_eyes_publication_refuses_the_author_a_beneficiary_a_non_person_and_an_increase_beyond_the_publisher()
    {
        Guid author = Guid.NewGuid(), publisher = Guid.NewGuid();
        string[] added = ["hse.ptw.approve"];
        var holds = new HashSet<string>(["hse.ptw.approve"]);
        Assert.Null(TenantRolePolicy.PublishRefusal(publisher, author, true, false, false, added, holds));
        Assert.Equal(TenantRolePolicy.PublisherIsAuthor, TenantRolePolicy.PublishRefusal(author, author, true, false, false, added, holds));
        Assert.Equal(TenantRolePolicy.PublisherNotHuman, TenantRolePolicy.PublishRefusal(publisher, author, false, false, false, added, holds));
        Assert.Equal(TenantRolePolicy.SelfElevation, TenantRolePolicy.PublishRefusal(publisher, author, true, true, false, added, holds));
        Assert.Equal(TenantRolePolicy.SelfElevation, TenantRolePolicy.PublishRefusal(publisher, author, true, false, true, added, holds));
        Assert.Equal(TenantRolePolicy.ExceedsAuthority, TenantRolePolicy.PublishRefusal(publisher, author, true, false, false, added, new HashSet<string>()));
        // A pure reduction is not an increase: an assigned publisher may publish it, but never as the author.
        Assert.Null(TenantRolePolicy.PublishRefusal(publisher, author, true, true, true, [], new HashSet<string>()));
        Assert.Equal(TenantRolePolicy.PublisherIsAuthor, TenantRolePolicy.PublishRefusal(author, author, true, true, true, [], new HashSet<string>()));
    }

    [Fact]
    public void Author_ceiling_and_difference_are_exact()
    {
        Assert.True(TenantRolePolicy.WithinAuthorCeiling(["a.read"], new HashSet<string>(["a.read", "b.read"])));
        Assert.False(TenantRolePolicy.WithinAuthorCeiling(["a.write"], new HashSet<string>(["a.read"])));
        var diff = TenantRolePolicy.Diff(["hse.ptw.read"], ["hse.ptw.read", "hse.ptw.write"], Grants(("safety-permit", AccessLevel.View)), Grants(("safety-permit", AccessLevel.Create)));
        Assert.Equal(["hse.ptw.write"], diff.Added); Assert.Empty(diff.Removed);
        Assert.Equal(("safety-permit", AccessLevel.View, AccessLevel.Create), Assert.Single(diff.Modules));
    }

    [Fact]
    public void Reached_levels_describe_a_fixed_bundle_read_only()
    {
        var reached = TenantRolePolicy.Reached(["hse.ptw.read", "daily.noon.write", "membership.manage"]);
        Assert.Equal(AccessLevel.View, reached["safety-permit"]);
        Assert.Equal(AccessLevel.Create, reached["operations"]);
        Assert.Equal(AccessLevel.None, reached["settings"]);
    }

    [Theory]
    [InlineData("Captain role for the harbour fleet", true)]
    [InlineData("Line one\nline two", true)]
    [InlineData("   ", false)]
    [InlineData("", false)]
    [InlineData("bell\u0007", false)]
    public void Change_reason_is_bounded_and_free_of_control_characters(string reason, bool valid) => Assert.Equal(valid, TenantRolePolicy.ValidReason(reason));

    // SYSADMIN-01 (PO UAT 13.12.2026): the editor shows, per module, the highest level the author can grant in full.
    [Fact]
    public void Author_max_levels_stop_at_the_first_level_with_a_missing_permission()
    {
        var author = new HashSet<string>(["hse.ptw.read", "hse.ptw.write", "hse.ptw.gas.record", "hse.risk.read", "directory.read", "directory.write"], StringComparer.Ordinal);
        var max = TenantRolePolicy.AuthorMaxLevels(Catalog, author);
        Assert.Equal(AccessLevel.Create, max["safety-permit"]);
        Assert.Equal(AccessLevel.View, max["safety-risk"]);
        Assert.Equal(AccessLevel.None, max["personnel"]);
        Assert.Equal(TenantRolePolicy.Modules, max.Keys);
        // fleet: directory.read (View) and directory.write (Create); no catalog permission at Approve/Manage, so nothing caps it.
        Assert.Equal(AccessLevel.Manage, max["fleet"]);
        // An author holding everything reaches Manage everywhere; an automated role never above Create.
        var everything = new HashSet<string>(Catalog, StringComparer.Ordinal);
        Assert.All(TenantRolePolicy.AuthorMaxLevels(Catalog, everything).Values, l => Assert.Equal(AccessLevel.Manage, l));
        Assert.All(TenantRolePolicy.AuthorMaxLevels(Catalog, everything, automated: true).Values, l => Assert.True(l <= AccessLevel.Create));
        // The levels it allows are exactly the ones WithinAuthorCeiling accepts.
        foreach (var (module, level) in max)
            Assert.True(TenantRolePolicy.WithinAuthorCeiling(TenantRolePolicy.Permissions(Grants((module, level)), Catalog, false), author), module);
    }

    [Fact]
    public void Exceeding_modules_name_where_the_author_lacks_an_added_permission()
    {
        var author = new HashSet<string>(["hse.ptw.read", "crew.read"], StringComparer.Ordinal);
        Assert.Equal(["safety-permit", "personnel"], TenantRolePolicy.ExceedingModules(["crew.profile.medical.read", "hse.ptw.approve", "hse.ptw.read", "membership.manage"], author));
        Assert.Empty(TenantRolePolicy.ExceedingModules(["hse.ptw.read"], author));
    }
}
