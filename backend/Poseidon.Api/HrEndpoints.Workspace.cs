using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SCREENS-HR / 52.01 Rev6 HR01, HR03, HR04, HR05 and 13.05 people-workspace + crew-assignments: the reads and the
// missing creates the screens need. The person is always the existing crew.Persons row; no second person store exists.
// NameState: Visible, NotRecorded (no name declared), Restricted (no identity authority) or Unavailable (storage/legacy).
public sealed record HrPersonLabelDto(Guid Id, string? DisplayName, string NameState);
public sealed record HrCrewRecordDto(Guid AssignmentId, Guid VesselId, string Status);
public sealed record HrPersonEmploymentDto(Guid Id, Guid LegalEntityId, string EmployeeNo, string EmploymentType, string State);
// An approved plan that covers now. It is a plan, never proof that the person is on board or on duty.
public sealed record HrPersonPlanDto(Guid AssignmentId, string Kind, Guid? VesselId, Guid? PositionId, DateTimeOffset PlannedFrom, DateTimeOffset PlannedTo);
// Employments/CurrentPlans are null (not empty) when the reader lacks the matching permission.
public sealed record HrPersonListItemDto(Guid Id, string? DisplayName, string NameState, string PersonType, string MasterState,
    HrPersonEmploymentDto[]? Employments, HrPersonPlanDto[]? CurrentPlans);
public sealed record HrPersonPageDto(HrPersonListItemDto[] Items, int Offset, bool HasMore, bool WindowTruncated, bool SearchAvailable);

public sealed record HrCapabilitiesDto(bool LegalEntityRead, bool LegalEntityWrite, bool PersonRead, bool PersonWrite, bool PersonVerify, bool IdentityWrite,
    bool EmploymentRead, bool EmploymentWrite, bool EmploymentApprove, bool OrganizationRead, bool OrganizationWrite, bool OrganizationApprove,
    bool AssignmentRead, bool AssignmentWrite, bool AssignmentApprove, bool ActualRecord, bool CredentialRead);
public sealed record HrCompanyOptionDto(Guid Id, string Code, string Name, string Status, string? HrTimeZone);
public sealed record HrVesselOptionDto(Guid Id, string Code, string Name);
public sealed record HrPositionOptionDto(Guid Id, Guid VesselId, string Code, string? Rank, string? Capacity, string? Department, string Provenance);
public sealed record HrWorkspaceDto(HrCapabilitiesDto Capabilities, HrCompanyOptionDto[] LegalEntities, HrVesselOptionDto[] Vessels, HrPositionOptionDto[] Positions, bool Truncated,
    HrLeaveCapabilitiesDto Leave, HrContractCapabilitiesDto Contracts, HrShiftCapabilitiesDto Shifts, HrRuleCapabilitiesDto Rules);

public sealed record HrDepartmentDto(Guid Id, Guid LegalEntityId, string Code, string Name, Guid? ParentId, string State, DateTimeOffset? EffectiveFrom,
    DateTimeOffset? EffectiveTo, DateTimeOffset? ApprovedAt, long Revision, uint Version, bool CanApprove, HrStateChangeDto[]? StateChanges = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrPersonCreateCommand(string? PersonType, string? DisplayName, string? SourceKind, string? SourceRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrDepartmentCreateCommand(Guid? LegalEntityId, string? Code, string? Name, Guid? ParentId, DateTimeOffset? EffectiveFrom);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrDepartmentUpdateCommand(uint? ExpectedVersion, string? Name, Guid? ParentId, DateTimeOffset? EffectiveFrom);

public static partial class HrEndpoints
{
    private const int PeopleWindow = 1000, PeoplePage = 25;

    // The people workspace opens for any of its tabs; every tab re-checks its own permission on the server.
    internal static bool ShowsPeople(TrustedActor? a) =>
        Allowed(a, "hr.person.read") || Allowed(a, "hr.legal_entity.read") || Allowed(a, "hr.organization.read") || ShowsLeave(a) || ShowsContracts(a) || ShowsShifts(a) || ShowsRules(a);

    private static void MapWorkspaceScreens(RouteGroupBuilder g)
    {
        g.MapGet("/workspace", (Delegate)((HttpContext h) => GetWorkspace(h))).WithName("HrGetWorkspace")
            .WithSummary("HR screen capabilities and authorized selection lists").Produces<HrWorkspaceDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/people", (HttpContext h, string? q, string? personType, string? masterState, string? legalEntityId, string? offset) => ListPeople(h)).WithName("HrListPeople")
            .Produces<HrPersonPageDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/departments", (HttpContext h, string? legalEntityId) => ListDepartments(h)).WithName("HrListDepartments")
            .Produces<HrListDto<HrDepartmentDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/departments/{id:guid}", (Guid id, HttpContext h) => GetDepartment(id, h)).WithName("HrGetDepartment")
            .Produces<HrDepartmentDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);

        Command<HrPersonCreateCommand, HrPersonDto>(g.MapPost("/people", (Delegate)((HttpContext h) =>
            Run<HrPersonCreateCommand>(h, "HrPersonCreate", "hr.person.write", null, null, CreatePerson, PersonRepresentation))), "HrCreatePerson");
        Command<HrDepartmentCreateCommand, HrDepartmentDto>(g.MapPost("/departments", (Delegate)((HttpContext h) =>
            Run<HrDepartmentCreateCommand>(h, "HrDepartmentCreate", "hr.organization.write", null, null, CreateDepartment, DepartmentRepresentation))), "HrCreateDepartment");
        Command<HrDepartmentUpdateCommand, HrDepartmentDto>(g.MapPut("/departments/{id:guid}", (Guid id, HttpContext h) =>
            Run<HrDepartmentUpdateCommand>(h, "HrDepartmentUpdate", "hr.organization.write", id, null, UpdateDepartment, DepartmentRepresentation)), "HrUpdateDepartment");
        Command<HrStatusCommand, HrDepartmentDto>(g.MapPost("/departments/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrStatusCommand>(h, "HrDepartmentStatus", "hr.organization.write", id, null, DepartmentStatus, DepartmentRepresentation)), "HrChangeDepartmentStatus");
    }

    // ---------- Names: one crew identity policy for both the crew and the HR screens ----------
    internal static HrPersonLabelDto Label(HttpContext h, TrustedActor a, Person p) => Label(h.RequestServices, a, p);
    internal static HrPersonLabelDto Label(IServiceProvider services, TrustedActor a, Person p)
    {
        if (!services.GetRequiredService<CrewIdentityPolicy>().Allows(a, false)) return new(p.Id, null, "Restricted");
        // UAT-QA-015 (29.12.2026): a legacy row that never held a name (the synthetic seed people, a person created before protected
        // storage) has nothing unreadable: no name was recorded. Only legacy plaintext awaiting conversion stays Unavailable.
        if (p.IdentityStorageState != "ProtectedV1")
            return new(p.Id, null, p.FullName == null && p.ProtectedFullName == null ? "NotRecorded" : "Unavailable");
        try
        {
            var name = CrewIdentityStorage.Open(p, services.GetRequiredService<CrewProfileProtection>()).Name;
            return new(p.Id, name, name == null ? "NotRecorded" : "Visible");
        }
        catch (CryptographicException) { return new(p.Id, null, "Unavailable"); }
    }

    // Employment/assignment rows carry a person label only for readers of the person master.
    private static async Task<Dictionary<Guid, HrPersonLabelDto>> Labels(HttpContext h, TrustedActor a, IEnumerable<Guid> people)
    {
        if (!Allowed(a, "hr.person.read")) return [];
        var ids = people.Distinct().ToArray();
        var rows = await h.RequestServices.GetRequiredService<PoseidonDbContext>().Persons.AsNoTracking().Where(x => ids.Contains(x.Id)).ToArrayAsync(h.RequestAborted);
        return rows.ToDictionary(x => x.Id, x => Label(h, a, x));
    }

    // ---------- Reads ----------
    private static async Task<IResult> GetWorkspace(HttpContext h)
    {
        var resolved = h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);
        if (resolved is not { } a || !ShowsPeople(a) && !Allowed(a, "hr.employment.read") && !Allowed(a, "hr.assignment.read")) return await Fail(h, ReadAction, 403, "permission_denied");
        if (h.Request.Query.Count != 0) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        bool Can(string permission) => Allowed(a, permission);
        bool Write(string permission) => a.HasWriteAttribution && Allowed(a, permission);
        bool Decide(string permission) => Decides(h, a, permission);
        // A person who only sees the own shifts needs no company list.
        var lists = a.TenantWideRead || a.TenantWideManage;
        var companies = await db.Companies.AsNoTracking().Where(x => lists).OrderBy(x => x.Code).Take(501)
            .Select(x => new HrCompanyOptionDto(x.Id, x.Code, x.Name, x.LegalEntityStatus, x.HrTimeZone)).ToArrayAsync(ct);
        var vessels = await a.Scope(db.Vessels.AsNoTracking()).OrderBy(x => x.Code).Take(501).Select(x => new HrVesselOptionDto(x.Id, x.Code, x.Name)).ToArrayAsync(ct);
        var positions = Array.Empty<HrPositionOptionDto>();
        if (Can("hr.assignment.read") || Can("hr.organization.read"))
        {
            var visible = vessels.Take(500).Select(x => x.Id).ToArray();
            positions = await db.CrewPositions.AsNoTracking().Where(x => visible.Contains(x.VesselId)).OrderBy(x => x.VesselId).ThenBy(x => x.Code).ThenBy(x => x.Id).Take(2001)
                .Select(x => new HrPositionOptionDto(x.Id, x.VesselId, x.Code, x.Rank, x.Capacity, x.Department, x.Provenance)).ToArrayAsync(ct);
        }
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrWorkspaceDto(
            new(Can("hr.legal_entity.read"), Write("hr.legal_entity.write"), Can("hr.person.read"), Write("hr.person.write"), Decide("hr.person.verify"),
                Write("hr.person.write") && h.RequestServices.GetRequiredService<CrewIdentityPolicy>().Allows(a, true),
                Can("hr.employment.read"), Write("hr.employment.write"), Decide("hr.employment.approve"),
                Can("hr.organization.read"), Write("hr.organization.write"), Decide("hr.organization.approve"),
                Can("hr.assignment.read"), Write("hr.assignment.write"), Decide("hr.assignment.approve"), Write("hr.actual.record"), Can(CredentialRead)),
            companies.Take(500).ToArray(), vessels.Take(500).ToArray(), positions.Take(2000).ToArray(),
            companies.Length > 500 || vessels.Length > 500 || positions.Length > 2000, LeaveCapabilities(h, a), ContractCapabilities(h, a), ShiftCapabilities(h, a), RuleCapabilities(h, a)));
    }

    private sealed record PeopleQuery(string? Text, string? PersonType, string? MasterState, Guid? LegalEntityId, int Offset);
    private static PeopleQuery? ReadPeopleQuery(HttpContext h)
    {
        string[] keys = ["q", "personType", "masterState", "legalEntityId", "offset"];
        if (h.Request.Query.Any(x => !keys.Contains(x.Key, StringComparer.Ordinal) || x.Value.Count != 1)) return null;
        string? Value(string key) => h.Request.Query.TryGetValue(key, out var v) ? v.ToString() : null;
        var text = Value("q")?.Trim();
        var (type, state, company, offsetText) = (Value("personType"), Value("masterState"), Value("legalEntityId"), Value("offset"));
        var offset = 0;
        Guid? companyId = null;
        if (text is { Length: 0 or > 100 } || text?.Any(char.IsControl) == true || type != null && !HrPersonPolicy.ValidType(type) ||
            state != null && !HrPersonPolicy.States.Contains(state, StringComparer.Ordinal) ||
            offsetText != null && (!int.TryParse(offsetText, NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > PeopleWindow)) return null;
        if (company != null)
        {
            if (!Guid.TryParseExact(company, "D", out var id) || id == Guid.Empty) return null;
            companyId = id;
        }
        return new(text, type, state, companyId, offset);
    }

    // 52.01 paragraph:965-967: name, company, position and state; never health, identity document or wage data. Names are
    // stored encrypted, so sorting and search run over one bounded window after the reader's identity authority is applied.
    private static async Task<IResult> ListPeople(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.person.read"); if (denied != null) return denied;
        var a = actor!;
        if (ReadPeopleQuery(h) is not { } query) return await Fail(h, ReadAction, 400, "invalid_query");
        var employmentRead = Allowed(a, "hr.employment.read");
        // A company filter would disclose the employment relation itself.
        if (query.LegalEntityId != null && !employmentRead) return await Fail(h, ReadAction, 403, "permission_denied");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var people = db.Persons.AsNoTracking();
        if (query.PersonType is { } type) people = people.Where(x => x.PersonType == type);
        if (query.MasterState is { } state) people = people.Where(x => x.MasterState == state);
        if (query.LegalEntityId is { } company) people = people.Where(x => db.Employments.Any(e => e.PersonId == x.Id && e.LegalEntityId == company && e.State != "Cancelled"));
        var window = await people.OrderBy(x => x.Id).Take(PeopleWindow + 1).ToArrayAsync(ct);
        var rows = window.Take(PeopleWindow).Select(x => (Person: x, Label: Label(h, a, x))).ToArray();
        var ids = rows.Select(x => x.Person.Id).ToArray();
        Employment[] employments = employmentRead ? await db.Employments.AsNoTracking().Where(x => ids.Contains(x.PersonId) && x.State != "Cancelled")
            .OrderByDescending(x => x.StartAt).ThenBy(x => x.Id).ToArrayAsync(ct) : [];
        var byPerson = employments.ToLookup(x => x.PersonId);
        if (query.Text is { } text)
            rows = rows.Where(x => x.Label.DisplayName?.Contains(text, StringComparison.OrdinalIgnoreCase) == true ||
                byPerson[x.Person.Id].Any(e => e.EmployeeNo.Contains(text, StringComparison.OrdinalIgnoreCase))).ToArray();
        var page = rows.OrderBy(x => x.Label.DisplayName == null).ThenBy(x => x.Label.DisplayName, StringComparer.InvariantCultureIgnoreCase).ThenBy(x => x.Person.Id)
            .Skip(query.Offset).Take(PeoplePage + 1).ToArray();
        var shown = page.Take(PeoplePage).Select(x => x.Person.Id).ToArray();
        HrAssignment[]? plans = null;
        if (Allowed(a, "hr.assignment.read"))
        {
            var now = h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            var visible = await a.Scope(db.Vessels.AsNoTracking()).Select(x => x.Id).ToArrayAsync(ct);
            plans = await db.HrAssignments.AsNoTracking().Where(x => shown.Contains(x.PersonId) && x.State == "Approved" && x.PlannedFrom <= now && x.PlannedTo > now &&
                (x.VesselId == null || visible.Contains(x.VesselId.Value))).OrderBy(x => x.PlannedFrom).ThenBy(x => x.Id).ToArrayAsync(ct);
        }
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        // The search text is never echoed or written to the audit: it may itself be personal data.
        return Results.Ok(new HrPersonPageDto(page.Take(PeoplePage).Select(x => new HrPersonListItemDto(x.Person.Id, x.Label.DisplayName, x.Label.NameState,
            x.Person.PersonType, x.Person.MasterState,
            employmentRead ? byPerson[x.Person.Id].Take(10).Select(e => new HrPersonEmploymentDto(e.Id, e.LegalEntityId, e.EmployeeNo, e.EmploymentType, e.State)).ToArray() : null,
            plans?.Where(p => p.PersonId == x.Person.Id).Select(p => new HrPersonPlanDto(p.Id, p.Kind, p.VesselId, p.PositionId, p.PlannedFrom, p.PlannedTo)).ToArray())).ToArray(),
            query.Offset, page.Length > PeoplePage, window.Length > PeopleWindow,
            employmentRead || h.RequestServices.GetRequiredService<CrewIdentityPolicy>().Allows(a, false)));
    }

    private static async Task<HrPersonDto?> PersonDetail(HttpContext h, TrustedActor a, Guid id)
    {
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        if (await Person(h, db, a, id, ct) is not { } dto) return null;
        var label = Label(h, a, await db.Persons.AsNoTracking().SingleAsync(x => x.Id == id, ct));
        HrCrewRecordDto[]? crew = null;
        // Links to the existing crew cards of the same person, inside the reader's crew permission and vessel scope only.
        if (a.Permissions.Contains("crew.read"))
        {
            var visible = await a.Scope(db.Vessels.AsNoTracking()).Select(x => x.Id).ToArrayAsync(ct);
            crew = await db.CrewAssignments.AsNoTracking().Where(x => x.PersonId == id && visible.Contains(x.VesselId)).OrderBy(x => x.VesselId).ThenBy(x => x.Id).Take(50)
                .Select(x => new HrCrewRecordDto(x.Id, x.VesselId, x.Status)).ToArrayAsync(ct);
        }
        return dto with { DisplayName = label.DisplayName, NameState = label.NameState, CrewRecords = crew };
    }

    // UAT5 T18: approval is offered only to an independent decider: the approval right and no author of the draft (HrDepartmentPolicy.ActivationRejection).
    private static HrDepartmentDto DepartmentDto(HttpContext h, TrustedActor a, HrDepartment x) => new(x.Id, x.LegalEntityId, x.Code, x.Name, x.ParentId, x.State, x.EffectiveFrom, x.EffectiveTo,
        x.ApprovedAt, x.Revision, x.Version,
        x.State == "Draft" && Writes(a, "hr.organization.write") && Decides(h, a, "hr.organization.approve") && HrAuthorship.Independent(x.Authors, a.Id.ToString()));
    private static async Task<object?> DepartmentRepresentation(Ctx c, Guid id) =>
        await c.Db.HrDepartments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row ? DepartmentDto(c.Http, c.Actor, row) : null;

    private static async Task<IResult> ListDepartments(HttpContext h)
    {
        var (a, denied) = await Reader(h, "hr.organization.read"); if (denied != null) return denied;
        if (!Filters(h, ["legalEntityId"], out var f) || !f.TryGetValue("legalEntityId", out var entity)) return await Fail(h, ReadAction, 400, "invalid_query");
        var db = h.RequestServices.GetRequiredService<PoseidonDbContext>();
        var rows = await db.HrDepartments.AsNoTracking().Where(x => x.LegalEntityId == entity).OrderBy(x => x.Code).Take(501).ToArrayAsync(h.RequestAborted);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrDepartmentDto>(rows.Take(500).Select(x => DepartmentDto(h, a!, x)).ToArray(), rows.Length > 500));
    }
    private static async Task<IResult> GetDepartment(Guid id, HttpContext h)
    {
        var (a, denied) = await Reader(h, "hr.organization.read", id); if (denied != null) return denied;
        var db = h.RequestServices.GetRequiredService<PoseidonDbContext>();
        return await Found(h, await db.HrDepartments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, h.RequestAborted) is { } row
            ? DepartmentDto(h, a!, row) with { StateChanges = await StateChanges(db, ["Department"], [row.Id], h.RequestAborted) } : null, id);
    }

    // ---------- Person create (HR04: shore staff have no vessel roster to be created from) ----------
    private static Task<Outcome> CreatePerson(Ctx c, Guid? _, Guid? __, HrPersonCreateCommand cmd)
    {
        var name = cmd.DisplayName?.Trim();
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!HrPersonPolicy.ValidType(cmd.PersonType)) errors["personType"] = ["closed_person_type_required"];
        if (name is not null && (!HrSourcePolicy.ValidText(name, 200) || !CrewIdentityData.Valid(name, null))) errors["displayName"] = ["text_1_200_required"];
        if (!HrSourcePolicy.ValidSourceKind(cmd.SourceKind)) errors["sourceKind"] = ["closed_source_kind_required"];
        if (!HrSourcePolicy.ValidSourceRef(cmd.SourceRef)) errors["sourceRef"] = ["text_1_200"];
        if (errors.Count > 0) return Task.FromResult(Outcome.Fail(400, "validation_failed", errors));
        var policy = c.Http.RequestServices.GetRequiredService<CrewIdentityPolicy>();
        var protection = c.Http.RequestServices.GetRequiredService<CrewProfileProtection>();
        if (name is not null && !policy.Allows(c.Actor, true)) return Task.FromResult(Outcome.Fail(403, "field_policy_denied"));
        if (name is not null && !protection.Available) return Task.FromResult(Outcome.Fail(503, "protected_storage_unavailable"));
        var person = new Person { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), Provenance = "UserDeclaredUnverified" };
        try { CrewIdentityStorage.Capture(person, name, null, protection); }
        catch (CryptographicException) { return Task.FromResult(Outcome.Fail(503, "protected_storage_unavailable")); }
        c.Db.Persons.Add(person);
        if (name is not null)
            c.Db.CrewIdentityRevisions.Add(new() { TenantId = person.TenantId, PersonId = person.Id, Revision = person.IdentityRevision,
                PolicyVersion = policy.Version, Purpose = policy.Purpose, Operation = "Declaration", SavedAt = c.Now });
        // Unknown stays an unrecorded value; a declared type starts the revision chain used by the independent verification.
        if (cmd.PersonType != "Unknown")
        {
            person.PersonType = cmd.PersonType!;
            person.MasterRevision = 1;
            Revision(c, person, "PersonType", cmd.PersonType, cmd.SourceKind!, cmd.SourceRef, null);
        }
        return Task.FromResult(Outcome.Ok(person.Id));
    }

    // ---------- Departments ----------
    // A parent of another company, or a retired/cancelled one, does not exist for this unit.
    private static Task<bool> ParentExists(Ctx c, Guid parent, Guid legalEntity) =>
        c.Db.HrDepartments.AnyAsync(x => x.Id == parent && x.LegalEntityId == legalEntity && (x.State == "Draft" || x.State == "Active"), c.Ct);

    private static async Task<Outcome> CreateDepartment(Ctx c, Guid? _, Guid? __, HrDepartmentCreateCommand cmd)
    {
        var errors = HrDepartmentPolicy.Validate(cmd.Code, true, cmd.Name, cmd.ParentId);
        if (cmd.LegalEntityId is null || cmd.LegalEntityId == Guid.Empty) errors["legalEntityId"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var entity = cmd.LegalEntityId!.Value;
        if (!await c.Db.Companies.AnyAsync(x => x.Id == entity, c.Ct) || cmd.ParentId is { } parent && !await ParentExists(c, parent, entity))
            return Outcome.Fail(404, "resource_not_found");
        var code = HrDepartmentPolicy.NormalizeCode(cmd.Code!);
        if (await c.Db.HrDepartments.AnyAsync(x => x.LegalEntityId == entity && x.Code == code, c.Ct)) return Outcome.Fail(409, "hr_department_code_duplicate");
        var row = new HrDepartment { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), LegalEntityId = entity, Code = code, Name = cmd.Name!.Trim(), ParentId = cmd.ParentId,
            EffectiveFrom = cmd.EffectiveFrom?.ToUniversalTime(), CreatedBy = c.ActorId, PreparedBy = c.ActorId, Authors = [c.ActorId], CreatedAt = c.Now };
        c.Db.HrDepartments.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> UpdateDepartment(Ctx c, Guid? id, Guid? _, HrDepartmentUpdateCommand cmd)
    {
        var row = await c.Db.HrDepartments.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = HrDepartmentPolicy.Validate(null, false, cmd.Name, cmd.ParentId);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        // paragraph:206: an active structure changes only through an approved change set (a later slice).
        if (row.State != "Draft") return Outcome.Fail(409, row.State == "Active" ? "hr_change_set_required" : "invalid_transition");
        if (cmd.ParentId is { } parent)
        {
            if (parent != row.Id && !await ParentExists(c, parent, row.LegalEntityId)) return Outcome.Fail(404, "resource_not_found");
            var nodes = await c.Db.HrDepartments.AsNoTracking().Where(x => x.LegalEntityId == row.LegalEntityId).Select(x => new { x.Id, x.ParentId }).ToArrayAsync(c.Ct);
            if (HrDepartmentPolicy.CreatesCycle(row.Id, parent, nodes.Select(x => new HrDepartmentPolicy.Node(x.Id, x.ParentId)))) return Outcome.Fail(409, "hr_department_cycle");
        }
        (row.Name, row.ParentId, row.EffectiveFrom, row.PreparedBy, row.Authors) =
            (cmd.Name!.Trim(), cmd.ParentId, cmd.EffectiveFrom?.ToUniversalTime(), c.ActorId, HrAuthorship.Add(row.Authors, c.ActorId));
        row.Revision = checked(row.Revision + 1);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> DepartmentStatus(Ctx c, Guid? id, Guid? _, HrStatusCommand cmd)
    {
        var row = await c.Db.HrDepartments.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (cmd.ExpectedVersion is null || cmd.TargetState is null || !HrDepartmentPolicy.States.Contains(cmd.TargetState) || !HrSourcePolicy.ValidReason(cmd.Reason, true) ||
            cmd.EndAt != null && cmd.TargetState != "Retired")
            return Outcome.Fail(400, "validation_failed", Errors(("targetState", "closed_state_expected_version_and_reason_required")));
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (!HrDepartmentPolicy.CanTransition(row.State, cmd.TargetState)) return Outcome.Fail(409, "invalid_transition");
        if (cmd.TargetState is "Active" or "Retired" && DecisionDenied(c, "hr.organization.approve") is { } denied) return denied;
        if (cmd.TargetState == "Active")
        {
            var entity = await c.Db.Companies.AsNoTracking().SingleAsync(x => x.Id == row.LegalEntityId, c.Ct);
            var parent = row.ParentId is { } parentId ? await c.Db.HrDepartments.AsNoTracking().SingleAsync(x => x.Id == parentId, c.Ct) : null;
            var rejected = HrDepartmentPolicy.ActivationRejection(row.EffectiveFrom, entity.LegalEntityStatus,
                entity.EffectiveFrom is { } from ? new HrPeriod(from, entity.EffectiveTo) : null, row.ParentId != null, parent?.State, parent?.EffectiveFrom,
                row.Authors, c.ActorId, c.Now);
            if (rejected != null) return Outcome.Fail(rejected switch { "separation_of_duties" => 403, "hr_reference_incomplete" => 422, _ => 409 }, rejected,
                rejected == "hr_reference_incomplete" ? Errors(("effectiveFrom", "required")) : null);
            (row.ApprovedBy, row.ApprovedAt) = (c.ActorId, c.Now);
        }
        if (cmd.TargetState == "Retired")
        {
            var end = (cmd.EndAt ?? c.Now).ToUniversalTime();
            if (end <= row.EffectiveFrom || end > c.Now) return Outcome.Fail(400, "validation_failed", Errors(("endAt", "past_end_after_start_required")));
            // paragraph:1022: dependent units are resolved first; nothing is moved or closed silently.
            if (await c.Db.HrDepartments.AnyAsync(x => x.ParentId == row.Id && (x.State == "Active" || x.State == "Draft"), c.Ct)) return Outcome.Fail(409, "hr_department_has_children");
            row.EffectiveTo = end;
        }
        StateChange(c, row.LegalEntityId, "Department", row.Id, row.State, cmd.TargetState, cmd.Reason!);
        row.State = cmd.TargetState;
        row.Revision = checked(row.Revision + 1);
        return Outcome.Ok(row.Id);
    }
}
