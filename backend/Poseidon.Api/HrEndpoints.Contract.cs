using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SCREENS-HR-CONTRACT / 52.01 Rev6 HR08 (paragraph:282-313, 977-979, 1041-1052): a section of the 13.05 people-workspace.
// A contract never ends an employment, never signs anything and carries no wage or bank value.
public sealed record HrContractCapabilitiesDto(bool Read, bool Write, bool Verify, bool Activate, bool TypeWrite, bool TransferRead, bool TransferWrite, bool TransferApprove);
public sealed record HrContractTypeDto(Guid Id, Guid LegalEntityId, string Code, string Name, int? NoticeDays, string State, DateTimeOffset? ApprovedAt, long Revision, uint Version,
    string[] AllowedActions, HrStateChangeDto[]? StateChanges = null, string? NameEn = null);
// LastDay is the approved content; EffectiveLastDay is the day that really counts after an approved end or a replacement.
public sealed record HrContractDto(Guid Id, Guid EmploymentId, Guid PersonId, Guid LegalEntityId, Guid ContractTypeId, string ContractTypeCode, string ContractTypeName, Guid? PreviousContractId,
    Guid? ReplacedById, string Kind, string Code, string Rank, DateOnly ValidFrom, DateOnly? LastDay, DateOnly? EffectiveLastDay, string ZoneId, string? SourceKind, string? SourceRef,
    string EvidenceState, string State, string? Phase, string? Attention, DateOnly? EndLastDay, string? EndSourceRef, string? EndReasonCode, DateTimeOffset? SubmittedAt, DateTimeOffset? ActivatedAt,
    Guid? DocumentFileId, long Revision, uint Version, string[] AllowedActions, HrPersonLabelDto? Person = null, HrStateChangeDto[]? StateChanges = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrContractTypeCreateCommand(Guid? LegalEntityId, string? Code, string? Name, int? NoticeDays, string? NameEn = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrContractCreateCommand(Guid? EmploymentId, Guid? PreviousContractId, string? Kind, Guid? ContractTypeId, string? Code, string? Rank, DateOnly? ValidFrom, DateOnly? LastDay,
    string? SourceKind, string? SourceRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrContractUpdateCommand(uint? ExpectedVersion, Guid? ContractTypeId, string? Code, string? Rank, DateOnly? ValidFrom, DateOnly? LastDay, string? SourceKind, string? SourceRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrContractEndCommand(uint? ExpectedVersion, DateOnly? LastDay, string? SourceRef, string? ReasonCode);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrDecisionCommand(uint? ExpectedVersion, string? Action, string? ReasonCode);

public static partial class HrEndpoints
{
    internal static bool ShowsContracts(TrustedActor? a) => Allowed(a, "hr.contract.read") || Allowed(a, "hr.transfer.read");
    private static HrContractCapabilitiesDto ContractCapabilities(HttpContext h, TrustedActor a) => new(Allowed(a, "hr.contract.read"), Writes(a, "hr.contract.write"), Decides(h, a, "hr.contract.verify"),
        Decides(h, a, "hr.contract.activate"), Writes(a, "hr.contract.type.write"), Allowed(a, "hr.transfer.read"), Writes(a, "hr.transfer.write"), Decides(h, a, "hr.transfer.approve"));

    private static void MapContracts(RouteGroupBuilder g)
    {
        g.MapGet("/contract-types", (HttpContext h, string? legalEntityId) => ListContractTypes(h)).WithName("HrListContractTypes")
            .Produces<HrListDto<HrContractTypeDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/contracts", (HttpContext h, string? legalEntityId, string? employmentId, string? state) => ListContracts(h)).WithName("HrListContracts")
            .Produces<HrListDto<HrContractDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/contracts/{id:guid}", (Guid id, HttpContext h) => GetContract(id, h)).WithName("HrGetContract")
            .Produces<HrContractDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);

        Command<HrContractTypeCreateCommand, HrContractTypeDto>(g.MapPost("/contract-types", (Delegate)((HttpContext h) =>
            Run<HrContractTypeCreateCommand>(h, "HrContractTypeCreate", "hr.contract.type.write", null, null, CreateContractType, ContractTypeRepresentation))), "HrCreateContractType");
        Command<HrStatusCommand, HrContractTypeDto>(g.MapPost("/contract-types/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrStatusCommand>(h, "HrContractTypeStatus", "hr.contract.type.write", id, null, ContractTypeStatus, ContractTypeRepresentation)), "HrChangeContractTypeStatus");
        Command<HrContractCreateCommand, HrContractDto>(g.MapPost("/contracts", (Delegate)((HttpContext h) =>
            Run<HrContractCreateCommand>(h, "HrContractCreate", "hr.contract.write", null, null, CreateContract, ContractRepresentation))), "HrCreateContract");
        Command<HrContractUpdateCommand, HrContractDto>(g.MapPut("/contracts/{id:guid}", (Guid id, HttpContext h) =>
            Run<HrContractUpdateCommand>(h, "HrContractUpdate", "hr.contract.write", id, null, UpdateContract, ContractRepresentation)), "HrUpdateContract");
        Command<HrDecisionCommand, HrContractDto>(g.MapPost("/contracts/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrDecisionCommand>(h, "HrContractStatus", "hr.contract.write", id, null, ContractStatus, ContractRepresentation)), "HrChangeContractStatus");
        Command<HrDecisionCommand, HrContractDto>(g.MapPost("/contracts/{id:guid}/evidence", (Guid id, HttpContext h) =>
            Run<HrDecisionCommand>(h, "HrContractEvidence", "hr.contract.verify", id, null, DecideContractEvidence, ContractRepresentation)), "HrDecideContractEvidence");
        Command<HrDecisionCommand, HrContractDto>(g.MapPost("/contracts/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrDecisionCommand>(h, "HrContractDecision", "hr.contract.activate", id, null, DecideContract, ContractRepresentation)), "HrDecideContract");
        Command<HrContractEndCommand, HrContractDto>(g.MapPost("/contracts/{id:guid}/end", (Guid id, HttpContext h) =>
            Run<HrContractEndCommand>(h, "HrContractEnd", "hr.contract.write", id, null, RequestContractEnd, ContractRepresentation)), "HrRequestContractEnd");
    }

    private static Outcome? InvalidDecision(HrDecisionCommand cmd, string[] withReason, params string[] withoutReason) =>
        InvalidAction(HrContractPolicy.ReasonCodes, cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, withReason, withoutReason);

    // ---------- Contract types ----------
    private static async Task<Outcome> CreateContractType(Ctx c, Guid? _, Guid? __, HrContractTypeCreateCommand cmd)
    {
        var errors = HrContractPolicy.ValidateType(cmd.Code, cmd.Name, cmd.NoticeDays);
        BilingualText.Validate(errors, "nameEn", cmd.NameEn, 200);
        if (cmd.LegalEntityId is null || cmd.LegalEntityId == Guid.Empty) errors["legalEntityId"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var entity = cmd.LegalEntityId!.Value;
        if (!await c.Db.Companies.AnyAsync(x => x.Id == entity, c.Ct)) return Outcome.Fail(404, "resource_not_found");
        var code = HrDepartmentPolicy.NormalizeCode(cmd.Code!);
        if (await c.Db.HrContractTypes.AnyAsync(x => x.LegalEntityId == entity && x.Code == code && x.State != "Cancelled", c.Ct)) return Outcome.Fail(409, "hr_contract_type_code_duplicate");
        var row = new HrContractType { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), LegalEntityId = entity, Code = code, Name = cmd.Name!.Trim(), NameEn = BilingualText.Normalize(cmd.NameEn), NoticeDays = cmd.NoticeDays,
            CreatedBy = c.ActorId, CreatedAt = c.Now };
        c.Db.HrContractTypes.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> ContractTypeStatus(Ctx c, Guid? id, Guid? _, HrStatusCommand cmd)
    {
        var row = await c.Db.HrContractTypes.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (cmd.ExpectedVersion is null || cmd.TargetState is null || !HrContractPolicy.TypeStates.Contains(cmd.TargetState) || cmd.EndAt != null || !HrSourcePolicy.ValidReason(cmd.Reason, true))
            return Outcome.Fail(400, "validation_failed", Errors(("targetState", "closed_state_expected_version_and_reason_required")));
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (!HrLeavePolicy.CanTransitionType(row.State, cmd.TargetState)) return Outcome.Fail(409, "invalid_transition");
        if (cmd.TargetState is "Active" or "Retired" && DecisionDenied(c, "hr.contract.type.approve") is { } denied) return denied;
        if (cmd.TargetState == "Active")
        {
            var entity = await c.Db.Companies.AsNoTracking().SingleAsync(x => x.Id == row.LegalEntityId, c.Ct);
            if (HrLeavePolicy.TypeActivationRejection(entity.LegalEntityStatus, row.CreatedBy, c.ActorId) is { } rejected) return Reject(rejected);
            (row.ApprovedBy, row.ApprovedAt) = (c.ActorId, c.Now);
        }
        StateChange(c, row.LegalEntityId, "ContractType", row.Id, row.State, cmd.TargetState, cmd.Reason!);
        (row.State, row.Revision) = (cmd.TargetState, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    // ---------- Contracts ----------
    private static async Task<Outcome> CreateContract(Ctx c, Guid? _, Guid? __, HrContractCreateCommand cmd)
    {
        var errors = HrContractPolicy.Validate(cmd.Code, cmd.Rank, cmd.ValidFrom, cmd.LastDay, cmd.SourceKind, cmd.SourceRef);
        if (cmd.EmploymentId is null || cmd.EmploymentId == Guid.Empty) errors["employmentId"] = ["required"];
        if (cmd.ContractTypeId is null || cmd.ContractTypeId == Guid.Empty) errors["contractTypeId"] = ["required"];
        if (cmd.Kind is null || !HrContractPolicy.Kinds.Contains(cmd.Kind, StringComparer.Ordinal)) errors["kind"] = ["closed_kind_required"];
        else if ((cmd.Kind == "Initial") != (cmd.PreviousContractId is null)) errors["previousContractId"] = ["required_only_for_a_new_version"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var employment = await c.Db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.EmploymentId, c.Ct);
        // A contract type of another company does not exist for this employment.
        var type = employment == null ? null : await c.Db.HrContractTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.ContractTypeId && x.LegalEntityId == employment.LegalEntityId, c.Ct);
        if (employment == null || type == null) return Outcome.Fail(404, "resource_not_found");
        if (employment.State is not ("Draft" or "Active")) return Outcome.Fail(409, "hr_employment_not_active");
        if (type.State != "Active") return Outcome.Fail(409, "hr_contract_type_inactive");
        // No country or time zone is assumed: without the company time zone the days have no meaning (paragraph:52).
        var zone = await c.Db.Companies.Where(x => x.Id == employment.LegalEntityId).Select(x => x.HrTimeZone).SingleAsync(c.Ct);
        if (zone == null) return Outcome.Fail(422, "hr_reference_incomplete");
        var siblings = await c.Db.HrContracts.AsNoTracking().Where(x => x.EmploymentId == employment.Id).ToArrayAsync(c.Ct);
        var previous = cmd.PreviousContractId is { } p ? siblings.SingleOrDefault(x => x.Id == p) : null;
        if (cmd.PreviousContractId != null)
        {
            if (previous == null) return Outcome.Fail(404, "resource_not_found");
            if (HrContractPolicy.SuccessorRejection(cmd.Kind!, previous.State, previous.ValidFrom, cmd.ValidFrom!.Value) is { } rejected) return Reject(rejected);
            if (siblings.Any(x => x.PreviousContractId == previous.Id && x.State != "Cancelled")) return Outcome.Fail(409, "hr_contract_successor_open");
        }
        if (await ContractCodeTaken(c, employment.LegalEntityId, cmd.Code!, null, Lineage(siblings, previous))) return Outcome.Fail(409, "hr_contract_code_duplicate");
        var row = new HrContract { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = employment.LegalEntityId,
            ContractTypeId = type.Id, PreviousContractId = previous?.Id, Kind = cmd.Kind!, Code = cmd.Code!, Rank = cmd.Rank!, ValidFrom = cmd.ValidFrom!.Value, LastDay = cmd.LastDay, ZoneId = zone,
            SourceKind = cmd.SourceKind, SourceRef = cmd.SourceRef, EvidenceState = cmd.SourceRef == null ? "NotProvided" : "PendingVerification",
            Authors = HrIndependence.With(previous?.Authors ?? [], c.ActorId), CreatedBy = c.ActorId, CreatedAt = c.Now };
        c.Db.HrContracts.Add(row);
        return Outcome.Ok(row.Id);
    }

    // The versions a contract replaces, directly or indirectly. They may carry the same contract number.
    private static Guid[] Lineage(HrContract[] siblings, HrContract? from)
    {
        var ids = new List<Guid>();
        for (var at = from; at != null; at = siblings.SingleOrDefault(x => x.Id == at.PreviousContractId)) ids.Add(at.Id);
        return [.. ids];
    }
    private static Task<bool> ContractCodeTaken(Ctx c, Guid company, string code, Guid? self, Guid[] lineage) =>
        c.Db.HrContracts.AnyAsync(x => x.LegalEntityId == company && x.Code == code && x.State != "Cancelled" && x.Id != self && !lineage.Contains(x.Id), c.Ct);

    private static async Task<Outcome> UpdateContract(Ctx c, Guid? id, Guid? _, HrContractUpdateCommand cmd)
    {
        var row = await c.Db.HrContracts.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = HrContractPolicy.Validate(cmd.Code, cmd.Rank, cmd.ValidFrom, cmd.LastDay, cmd.SourceKind, cmd.SourceRef);
        if (cmd.ContractTypeId is null || cmd.ContractTypeId == Guid.Empty) errors["contractTypeId"] = ["required"];
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Draft") return Outcome.Fail(409, "invalid_transition");
        var type = await c.Db.HrContractTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.ContractTypeId && x.LegalEntityId == row.LegalEntityId, c.Ct);
        if (type == null) return Outcome.Fail(404, "resource_not_found");
        if (type.State != "Active") return Outcome.Fail(409, "hr_contract_type_inactive");
        var siblings = await c.Db.HrContracts.AsNoTracking().Where(x => x.EmploymentId == row.EmploymentId).ToArrayAsync(c.Ct);
        var previous = siblings.SingleOrDefault(x => x.Id == row.PreviousContractId);
        if (previous != null && HrContractPolicy.SuccessorRejection(row.Kind, previous.State, previous.ValidFrom, cmd.ValidFrom!.Value) is { } rejected) return Reject(rejected);
        if (await ContractCodeTaken(c, row.LegalEntityId, cmd.Code!, row.Id, Lineage(siblings, previous))) return Outcome.Fail(409, "hr_contract_code_duplicate");
        (row.ContractTypeId, row.Code, row.Rank, row.ValidFrom, row.LastDay) = (type.Id, cmd.Code!, cmd.Rank!, cmd.ValidFrom!.Value, cmd.LastDay);
        // Changed content needs a new check of the document, whatever was decided before.
        (row.SourceKind, row.SourceRef, row.EvidenceState, row.EvidenceDecidedBy, row.EvidenceDecidedAt) =
            (cmd.SourceKind, cmd.SourceRef, cmd.SourceRef == null ? "NotProvided" : "PendingVerification", null, null);
        (row.Authors, row.Revision) = (HrIndependence.With(row.Authors, c.ActorId), checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static Outcome MoveContract(Ctx c, HrContract row, string target, string? reason)
    {
        StateChange(c, row.LegalEntityId, "Contract", row.Id, row.State, target, reason ?? HrLeavePolicy.NoReason);
        (row.State, row.Revision) = (target, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> ContractStatus(Ctx c, Guid? id, Guid? _, HrDecisionCommand cmd)
    {
        var row = await c.Db.HrContracts.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidDecision(cmd, ["Cancel"], "Submit") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Draft") return Outcome.Fail(409, "invalid_transition");
        if (cmd.Action == "Cancel") return MoveContract(c, row, "Cancelled", cmd.ReasonCode);
        var employment = await c.Db.Employments.AsNoTracking().SingleAsync(x => x.Id == row.EmploymentId, c.Ct);
        var type = await c.Db.HrContractTypes.AsNoTracking().SingleAsync(x => x.Id == row.ContractTypeId, c.Ct);
        if (employment.State is not ("Draft" or "Active")) return Outcome.Fail(409, "hr_employment_not_active");
        if (HrContractPolicy.SubmitRejection(type.State, HrContractPolicy.EmploymentDays(new(employment.StartAt, employment.EndAt), row.ZoneId), new(row.ValidFrom, row.LastDay), row.EvidenceState)
            is { } rejected) return Reject(rejected);
        // Somebody who checked the document and then submits the returned draft is no longer independent: the document is checked again.
        if (row.EvidenceDecidedBy == c.ActorId) (row.EvidenceState, row.EvidenceDecidedBy, row.EvidenceDecidedAt) = ("PendingVerification", null, null);
        (row.SubmittedBy, row.SubmittedAt, row.Authors) = (c.ActorId, c.Now, HrIndependence.With(row.Authors, c.ActorId));
        return MoveContract(c, row, "InReview", null);
    }

    private static async Task<Outcome> DecideContractEvidence(Ctx c, Guid? id, Guid? _, HrDecisionCommand cmd)
    {
        var row = await c.Db.HrContracts.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidDecision(cmd, ["RejectEvidence"], "VerifyEvidence") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "InReview" || row.EvidenceState != "PendingVerification") return Outcome.Fail(409, "invalid_transition");
        // SEC-HARDEN-20261225 (06-HR-FIN-02): nobody checks the document of the own contract (any account ever linked to the contract's person), as for leave and placements.
        if (!HrIndependence.May(c.ActorId, row.Authors) || await IsOwn(c, row.PersonId)) return Outcome.Fail(403, "separation_of_duties");
        var target = cmd.Action == "VerifyEvidence" ? "Verified" : "Rejected";
        StateChange(c, row.LegalEntityId, "ContractEvidence", row.Id, "Proposed", target, cmd.ReasonCode ?? HrLeavePolicy.NoReason);
        (row.EvidenceState, row.EvidenceDecidedBy, row.EvidenceDecidedAt, row.Revision) = (target, c.ActorId, c.Now, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> DecideContract(Ctx c, Guid? id, Guid? _, HrDecisionCommand cmd)
    {
        var row = await c.Db.HrContracts.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidDecision(cmd, ["Return", "Reject", "RefuseEnd"], "Activate", "ApproveEnd") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != (cmd.Action is "ApproveEnd" or "RefuseEnd" ? "EndRequested" : "InReview")) return Outcome.Fail(409, "invalid_transition");
        // SEC-HARDEN-20261225 (06-HR-FIN-02): the own contract (it feeds the monthly pay account) is never activated, returned, rejected or ended by its own person.
        if (await IsOwn(c, row.PersonId)) return Outcome.Fail(403, "separation_of_duties");
        if (cmd.Action is "ApproveEnd" or "RefuseEnd")
        {
            // A refused and repeated request is another version of the same end: nobody who asked for any of them decides.
            if (await EndAuthors(c.Db, [row.Id]).AnyAsync(x => x.ActorId == c.ActorId, c.Ct)) return Outcome.Fail(403, "separation_of_duties");
            if (cmd.Action == "RefuseEnd")
            {
                (row.EndLastDay, row.EndSourceRef, row.EndReasonCode, row.EndRequestedBy) = (null, null, null, null);
                return MoveContract(c, row, "Active", cmd.ReasonCode);
            }
            // Only the contract ends. The employment is ended by its own plan.
            (row.EffectiveLastDay, row.EndDecidedBy, row.EndDecidedAt) = (row.EndLastDay, c.ActorId, c.Now);
            return MoveContract(c, row, "Terminated", row.EndReasonCode);
        }
        if (!HrIndependence.May(c.ActorId, row.Authors)) return Outcome.Fail(403, "separation_of_duties");
        if (cmd.Action == "Return") return MoveContract(c, row, "Draft", cmd.ReasonCode);
        if (cmd.Action == "Reject") return MoveContract(c, row, "Cancelled", cmd.ReasonCode);

        var employment = await c.Db.Employments.AsNoTracking().SingleAsync(x => x.Id == row.EmploymentId, c.Ct);
        var type = await c.Db.HrContractTypes.AsNoTracking().SingleAsync(x => x.Id == row.ContractTypeId, c.Ct);
        var previous = row.PreviousContractId is { } p ? await c.Db.HrContracts.SingleAsync(x => x.Id == p, c.Ct) : null;
        if (previous != null)
        {
            if (HrContractPolicy.SuccessorRejection(row.Kind, previous.State, previous.ValidFrom, row.ValidFrom) is { } blocked) return Reject(blocked);
            // The older version stays in force until this very transaction; its own content does not change.
            previous.EffectiveLastDay = HrContractPolicy.ReplacedLastDay(previous.EffectiveLastDay, row.ValidFrom);
            MoveContract(c, previous, "Superseded", row.Kind);
        }
        var others = await c.Db.HrContracts.AsNoTracking().Where(x => x.EmploymentId == row.EmploymentId && x.Id != row.Id && x.Rank == "Primary" && HrContractPolicy.ApprovedStates.Contains(x.State)).ToArrayAsync(c.Ct);
        if (HrContractPolicy.ActivationRejection(employment.State, type.State, HrContractPolicy.EmploymentDays(new(employment.StartAt, employment.EndAt), row.ZoneId), new(row.ValidFrom, row.LastDay),
            row.EvidenceState, row.Rank, others.Select(x => new HrContractPolicy.Days(x.ValidFrom, x.Id == previous?.Id ? previous.EffectiveLastDay : x.EffectiveLastDay))) is { } rejected) return Reject(rejected);
        (row.EffectiveLastDay, row.ActivatedBy, row.ActivatedAt) = (row.LastDay, c.ActorId, c.Now);
        return MoveContract(c, row, "Active", null);
    }

    private static async Task<Outcome> RequestContractEnd(Ctx c, Guid? id, Guid? _, HrContractEndCommand cmd)
    {
        var row = await c.Db.HrContracts.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = HrMovementPolicy.Validate(cmd.ReasonCode, cmd.SourceRef, "sourceRef", true);
        if (cmd.LastDay is null) errors["lastDay"] = ["required"];
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Active") return Outcome.Fail(409, "invalid_transition");
        if (!new HrContractPolicy.Days(row.ValidFrom, row.EffectiveLastDay).Contains(cmd.LastDay!.Value)) return Reject("hr_contract_end_outside_period");
        (row.EndLastDay, row.EndSourceRef, row.EndReasonCode, row.EndRequestedBy) = (cmd.LastDay, cmd.SourceRef, cmd.ReasonCode, c.ActorId);
        return MoveContract(c, row, "EndRequested", cmd.ReasonCode);
    }

    // ---------- Representations ----------
    private static HrContractTypeDto ContractTypeDto(HttpContext h, TrustedActor a, HrContractType x)
    {
        var write = Writes(a, "hr.contract.type.write");
        var approve = write && Decides(h, a, "hr.contract.type.approve");
        return new(x.Id, x.LegalEntityId, x.Code, x.Name, x.NoticeDays, x.State, x.ApprovedAt, x.Revision, x.Version,
            Actions((approve && x.State == "Draft" && a.Id.ToString() != x.CreatedBy, "Active"), (write && x.State == "Draft", "Cancelled"), (approve && x.State == "Active", "Retired")), NameEn: x.NameEn);
    }
    private static async Task<object?> ContractTypeRepresentation(Ctx c, Guid id) =>
        await c.Db.HrContractTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row ? ContractTypeDto(c.Http, c.Actor, row) : null;

    private static IQueryable<HrStateChange> EndAuthors(PoseidonDbContext db, Guid[] contracts) =>
        db.HrStateChanges.AsNoTracking().Where(x => x.SubjectKind == "Contract" && x.ToState == "EndRequested" && contracts.Contains(x.SubjectId));

    private static async Task<HrContractDto[]> Contracts(HttpContext h, PoseidonDbContext db, TrustedActor a, HrContract[] rows, DateTimeOffset now, CancellationToken ct)
    {
        var typeIds = rows.Select(x => x.ContractTypeId).Distinct().ToArray();
        var types = await db.HrContractTypes.AsNoTracking().Where(x => typeIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var ids = rows.Select(x => (Guid?)x.Id).ToArray();
        var next = await db.HrContracts.AsNoTracking().Where(x => ids.Contains(x.PreviousContractId) && x.State != "Cancelled").ToDictionaryAsync(x => x.PreviousContractId!.Value, x => x.Id, ct);
        var (me, write, verify, activate) = (a.Id.ToString(), Writes(a, "hr.contract.write"), Decides(h, a, "hr.contract.verify"), Decides(h, a, "hr.contract.activate"));
        var asked = await EndAuthors(db, rows.Where(x => x.State == "EndRequested").Select(x => x.Id).ToArray()).Where(x => x.ActorId == me).Select(x => x.SubjectId).ToArrayAsync(ct);
        var self = verify || activate ? await OwnPersons(db, a.Id, ct) : [];
        return rows.Select(x =>
        {
            var type = types[x.ContractTypeId];
            Guid? successor = next.TryGetValue(x.Id, out var s) ? s : null;
            var (effective, today) = (new HrContractPolicy.Days(x.ValidFrom, x.EffectiveLastDay), HrContractPolicy.Day(now, x.ZoneId));
            var other = HrIndependence.May(me, x.Authors) && !self.Contains(x.PersonId);
            var (draft, review, active) = (write && x.State == "Draft", x.State == "InReview", write && x.State == "Active");
            var checks = verify && other && review && x.EvidenceState == "PendingVerification";
            var decides = activate && other && review;
            var ends = activate && x.State == "EndRequested" && !asked.Contains(x.Id) && !self.Contains(x.PersonId);
            return new HrContractDto(x.Id, x.EmploymentId, x.PersonId, x.LegalEntityId, x.ContractTypeId, type.Code, type.Name, x.PreviousContractId, successor, x.Kind, x.Code, x.Rank, x.ValidFrom, x.LastDay,
                x.EffectiveLastDay, x.ZoneId, x.SourceKind, x.SourceRef, x.EvidenceState, x.State, HrContractPolicy.Phase(x.State, effective, today),
                HrContractPolicy.Attention(x.State, effective, type.NoticeDays, today), x.EndLastDay, x.EndSourceRef, x.EndReasonCode, x.SubmittedAt, x.ActivatedAt, x.DocumentFileId, x.Revision, x.Version,
                Actions((draft, "Edit"), (draft, "Submit"), (draft, "Cancel"), (checks, "VerifyEvidence"), (checks, "RejectEvidence"), (decides && x.EvidenceState == "Verified", "Activate"),
                    (decides, "Return"), (decides, "Reject"), (active && successor == null, "Renew"), (active && successor == null, "Correct"), (active, "RequestEnd"), (ends, "ApproveEnd"), (ends, "RefuseEnd")));
        }).ToArray();
    }
    private static async Task<object?> ContractRepresentation(Ctx c, Guid id) =>
        await c.Db.HrContracts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row ? (await Contracts(c.Http, c.Db, c.Actor, [row], c.Now, c.Ct))[0] : null;

    // ---------- Reads ----------
    private static async Task<IResult> ListContractTypes(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.contract.read"); if (denied != null) return denied;
        if (!Filters(h, ["legalEntityId"], out var f)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrContractTypes.AsNoTracking();
        if (f.TryGetValue("legalEntityId", out var entity)) query = query.Where(x => x.LegalEntityId == entity);
        var rows = await query.OrderBy(x => x.LegalEntityId).ThenBy(x => x.Code).ThenBy(x => x.Id).Take(LeavePage + 1).ToArrayAsync(ct);
        var shown = rows.Take(LeavePage).ToArray();
        var changes = (await StateChanges(db, ["ContractType"], shown.Select(x => x.Id).ToArray(), ct)).ToLookup(x => x.SubjectId);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrContractTypeDto>(shown.Select(x => ContractTypeDto(h, actor!, x) with { StateChanges = changes[x.Id].ToArray() }).ToArray(), rows.Length > LeavePage));
    }

    private static async Task<IResult> ListContracts(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.contract.read"); if (denied != null) return denied;
        if (!LeaveFilters(h, ["legalEntityId", "employmentId"], HrContractPolicy.States, out var f, out var state)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrContracts.AsNoTracking();
        if (f.TryGetValue("legalEntityId", out var entity)) query = query.Where(x => x.LegalEntityId == entity);
        if (f.TryGetValue("employmentId", out var employment)) query = query.Where(x => x.EmploymentId == employment);
        if (state != null) query = query.Where(x => x.State == state);
        var rows = await query.OrderByDescending(x => x.ValidFrom).ThenByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Take(LeavePage + 1).ToArrayAsync(ct);
        var items = await Contracts(h, db, actor!, rows.Take(LeavePage).ToArray(), Clock(h), ct);
        var people = await Labels(h, actor!, items.Select(x => x.PersonId));
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrContractDto>(items.Select(x => x with { Person = people.GetValueOrDefault(x.PersonId) }).ToArray(), rows.Length > LeavePage));
    }

    private static async Task<IResult> GetContract(Guid id, HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.contract.read", id); if (denied != null) return denied;
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        return await Found(h, await db.HrContracts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is { } row
            ? (await Contracts(h, db, actor!, [row], Clock(h), ct))[0] with { StateChanges = await StateChanges(db, ["Contract", "ContractEvidence"], [row.Id], ct),
                Person = (await Labels(h, actor!, [row.PersonId])).GetValueOrDefault(row.PersonId) } : null, id);
    }
}
