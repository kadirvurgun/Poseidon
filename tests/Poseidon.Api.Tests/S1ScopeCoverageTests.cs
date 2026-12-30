using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// T-S1-002/003/004/007. Actual host, all registered mutation routes and real
// PostgreSQL. These tests do not infer positive-write coverage from declarations.
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    public async Task Current_mutation_routes_are_exhaustively_classified_and_authorized_in_the_actual_host()
    {
        await using var host = Host();
        var endpoints = host.Services.GetRequiredService<EndpointDataSource>().Endpoints;
        var observed = S1SecurityContract.ValidateEndpointInventory(endpoints);
        // S6 adds owning drafts, extraction and assigned Human assertion recording.
        // Historical native receipts remain unchanged; these are source denominators.
        // PLAN-1511-5201 adds 14 audited HR commands; PLAN-1511-5401 adds 3; main S2 bundle adds 1 (legal entity, person master, employment, plan, actual; QA: role cancel); PLAN-1511-5202 adds 7 tenant-scoped membership/delegation lifecycle commands; PLAN-1511-5802 adds 11 controlled document/evidence custody commands; S3 WP-B (DEV-028) adds 1 control lifecycle transition; S4 WP-D adds 1 DEV-034 sync reconciliation observation (no business effect); S5 WP-C adds 1 DEV-099 engine log WO/defect reference link; S5 WP-A adds 3 (DEV-040 override propose/decision, DEV-041 control candidates).
        // S6 WP-C (DEV-081) adds the two audited Tug submit/cancel lifecycle commands.
        // S6 WP-A adds 1 (DEV-044 renewal workflow transition).
        // S7 WP-C adds 15 (DEV-105/DEV-106 risk assessment and risk template/method commands).
        // S7 WP-D adds 3 (DEV-104 pre-survey checklist create/update/human verification).
        // S7 WP-B adds 7 (DEV-083 propose/respond/withdraw, DEV-084 GO/NO_GO record, DEV-085 tow equipment save/update/verify).
        // S7 WP-A adds 5 crew commands: DEV-048 credential assertion, DEV-049 matrix/record/sign-off, DEV-050 Safe Manning decision.
        // S8 WP-A adds 3 (DEV-108 measurement point save / reading record, DEV-109 postponement decision) and turns the
        // previously always-denied DEV-109 postponement route into an audited request command (critical +1, non-critical -1).
        // S8 WP-B adds 8 routes / 13 operations: DEV-054 execution transition + evidence, DEV-057 WO offline
        // enroll + action (6 variants), DEV-110 critical spare create/update and requisition propose/decide.
        // S8 WP-C adds 13: DEV-055 defect lifecycle start/assess/safeguard/lift/action/verify/effectiveness/close and DEV-103 service report create/update/submit/verify/amend.
        // S8 WP-D adds 10 (DEV-087 towage plan create/update/submit/decide/amend; DEV-088 briefing create/update/issue/amend/acknowledge).
        // S9 WP-B adds 16 routes / 21 operations: DEV-060 safety event create/update/submit/withdraw/triage/identity access/
        // team message/follow-up message, offline enroll + action (6 variants); DEV-061 investigation save/submit/review,
        // action create/step and closure.
        // S9 WP-A adds 1 (DEV-059 Master departure sign-off record).
        // S9 WP-C adds 7: DEV-062 voice draft create/update/confirm/reject + transcription observation; DEV-114 acknowledgement and content access.
        // S9 WP-D adds 12 (DEV-089 execution start/transition/event/verify; DEV-090 daily log create/update/submit/review;
        // DEV-111 drydock create/update/transition/verify).
        // S10 WP-C adds 2 routes / 7 operations: DEV-066 certificate renewal offline enroll + action (6 variants).
        // S10 WP-B adds 2 (DEV-092 tug operations offline snapshot prefetch + replay).
        // S10 WP-A adds 6: DEV-064 audit pack compile; DEV-113 mapping version, import stage, import decision, field evidence, finding->action link.
        // S6 WP-D redo (DEV-101/102) adds 2: SOF finalize/amend and downtime lifecycle human commands.
        // S11 WP-A adds 2 (DEV-070 reconciliation report create and data owner sign-off).
        // S11 WP-C adds 3 (DEV-073/093 regulatory review campaign create, item verdict, close).
        // S11 WP-B adds 1 (DEV-072 pilot metrics event submit).
        // S11 WP-D adds 9 (DEV-074/094 UAT threshold/run/result/finding/submit/attest/resolve; DEV-075 support check, gate decision).
        // Pilot kit adds 10 (DEV-076..079/095/096/121 program create, link, withdraw, feedback, issue report/triage/resolve,
        // measurement, week close, program decision).
        // QA S9/S10 notes hardening adds 1 (N7 late voice draft -> safety event DRAFT hand-off by the confirming human).
        // USER-ADMIN-01 adds 2 (membership create, membership grant revision).
        // USER-ADMIN-02 adds 3 (invitation reissue and acceptance as critical writes, invitation preview as a session observation).
        // USER-ADMIN-03 adds 1 (tenant invitation lifetime update).
        // SCREENS-MOC adds 7 (50.01 Rev3 s14-15 change create/update/submit/review/approve/cancel/revise).
        // SCREENS-HR-LEAVE adds 12 (leave type create/status; leave request create/update/status/decision/cancellation;
        // balance entry create/decision; absence create/status/decision).
        // SCREENS-VOYAGE: seven writes (watch handover save/state, voyage save/state/actual, arrival assessment, arrival decision).
        // SCREENS-MGMT-REVIEW adds 4 (63.04 s6-10 review create/draft save/meeting fact/cancel).
        // SCREENS-HR-CONTRACT adds 16 (contract type create/status; contract create/update/status/evidence/decision/end;
        // exit plan create/update/status/decision; transfer create/update/status/decision).
        // SCREENS-HR-SHIFT adds 12 (shift template create/update/status/decision; roster create/revise/amend/status/decision;
        // attendance create/update/decision).
        // SCREENS-CYBER adds 11 (vessel and company inventory save/state, control save/state/review, case save/decision, containment proposal/review).
        // SCREENS-INTEGRATION adds 12 (63.02 s3-7 connector and mapping create/draft save/submit/decide/revise/retire) and one observation (mapping dry run).
        // SCREENS-REMAINING-B adds 11 (17.01 s34 recommendation create/plan/step; 57.01 recognition program save/submit/decide/close and nomination save/submit/decide/withdraw).
        // SCREENS-CARGO adds 6 (declaration file save/state, retraction review, classification review, observation record/review).
        // SCREENS-WORKFLOW adds 6 definition commands (create, draft, submit, decide, revise, retire) and 1 observation (simulation).
        // FIELDS adds 3: the port calls of a voyage, the content and the decision of a maintenance job.
        // OPEN-KNOWLEDGE adds 5: culture refresh, learning card save/step, value measurement save/review; and one observation (assistant question).
        // Open governance adds 6: company rule save/decide, change impact and steps, voyage closing, management review steps.
        // OPEN-HR adds 5 (company HR setting create/update/status/decision; calculated leave credit).
        // OPEN-HR: contract document stage, upload and access (access is an observation).
        // OPEN-HR adds ten shift follow-up writes: own answers, swap and absence cases, attendance import and the person-account link.
        // OPEN-HR: places, company checklist.
        // OPEN-AUTOMATION workflow adds 14 (definition publish/unpublish; setting create/draft/submit/decide/revise/retire; run start/advance/cancel/assign; task vote/reassign).
        // OPEN-AUTOMATION integration adds 7 (activation create/state; run start/file/review/cancel/replay).
        // OPEN-CYBER-CREW: case step, authorisation on board, carried out containment, two restore test commands, approval and application of a rotation plan (+7).
        // FIELDS-SAFETY adds 7 (safety event file stage/upload/withdraw/access; safety record create/save/step; file access is the non-critical observation).
        // FIELDS-TUG-CREW adds 3: request, decision and withdrawal of closing a tug job.
        // SHIP-RECORD-BOOKS adds 2: one typed save and one step command for every ship record book and record kind.
        // PTW adds 5 (50.01 Rev3 N19-N39 permit create/draft save/step, isolation point step, gas reading).
        // IDEAS-RISK (PO UAT 05.12.2026) adds 7: idea save/submit/evaluate/benefit/implement/withdraw and the periodic risk review decision.
        // CONFIG-REPORTS adds 9: tenant definition save/decide, added-field values, saved report save/archive/schedule/run/due runs, tenant branding.
        // HR-PARTIAL-SCREENS-20261207 adds 11: catalog position create/edit/status and position link; training item create/edit/status/completion/verification;
        // qualification review open and decision.
        // REWARD-INCENTIVE-20261207 adds 14: rubric and catalog create/draft/command (6), program reward settings, rubric review open/command,
        // ledger reversal, award create/command and appeal create/command.
        // UAT2-DEFS-T02 adds 1 (risk method draft correction); UAT3-PTW adds 1 (SIMOPS overlap review).
        // UAT4-SIMOPS replaces that one with the six SIMOPS review record commands (create/draft/submit/review/revise/withdraw): +5.
        // UAT4-NOTIFY adds 1 (own notice mark-read).
        // UAT5-ACCESS adds 7: tenant role create/draft save/revise/publish/discard and role assignment/removal on a membership.
        // IDENTITY-LOCAL-01 adds 54 routes (32 critical, 22 observations) and moves invitation acceptance from the OIDC-session route
        // /api/v1/invitations/accept to the anonymous password route /api/v1/auth/invitation/accept (same operation id):
        // 11 anonymous/session sign-in observations (password, MFA challenge/verify/enrol, forced change, forgot/reset, e-mail verify,
        // LDAP sign-in, impersonation end); 10 own-account credential/second-factor/session/link-start observations; provider test;
        // critical: own LDAP link and unlink, own profile and avatar save/delete, 7 identity administration (credential create/status,
        // unlock, MFA reset, reset mail, session revoke-all, login-as), 3 job title / account profile, 3 identity policy, 8 user group,
        // 3 identity provider (create, update, administrator unlink) and 3 platform tenancy commands.
        // MD-01 adds 1: vessel retire/reactivate (POST /api/v1/vessels/{id}/status).
        // MD-02 adds 9: fleet group and vessel type create/update/status/delete (8) and the vessel classification command.
        // MD-04 adds 5: equipment activate/deactivate (POST /api/v1/equipment-hierarchy/{vessel}/{id}/status) and the tenant part
        // catalog create/update/status/delete.
        // MD-01 registry particulars adds 1 (POST /api/v1/vessels/{id}/registry-particulars).
        // MD-03 adds 4: tenant training type create/update/status/delete.
        // RAD-006 adds 1: vessel identity history entry (POST /api/v1/vessels/{id}/identity-history).
        // MD-03 equipment types add 4: tenant equipment type create/update/status/delete.
        // OFF-05/OFF-06 add 4 routes / 14 operations: permit-to-work and risk assessment offline enroll + action (6 variants each:
        // key enroll, renew, revoke, key lost, cleanup, replay). OFF-09 adds 2: offline policy setting propose and decision (maker-checker).
        // DEF-GRID-20261215 adds 4: delete of an unused vessel, job title, user group and identity provider.
        // UX-OPS-REMOVE adds 1: cancellation of a draft or open operational record (nine record families, one command).
        // UXF-20261221 adds 11: 8 critical (parameter change withdrawal, integration profile create/update/status/delete, AI settings save,
        // company rule draft discard, tenant logo save) and 3 observations (integration profile connection test, Copilot chat, AI translation).
        // NP-03 adds 3: due notice rule save and decision (maker-checker) and the own notice channel preference.
        // NP-12 adds purchasing and stock.
        // NP-11 adds the Master's SMS review and crew appraisal.
        // NP-05 adds emission factor sets and fuel reports.
        // NP-13 adds 10 finance writes (settings save/decision, budget save/step, invoice save/step, payment, portal link issue/revoke, portal
        // submission decision) and 3 anonymous supplier portal observations (view, quotation, invoice draft) that change no business record.
        // NP-06 adds 7 (crew self-service drafts, upload, withdrawal, correction requests, review, decision; the file access is an observation) and NP-09 adds 1 (starter copy). NP-05 adds 6 (emission factor sets and fuel reports).
        // NP-02 adds 7 (towage weather record create/correct/review/withdraw and the readiness change steps).
        // NP-07 adds 2: the own web push device registration and its removal.
        // NP-14 adds 9 payroll writes (wage scale save/step, monthly account save/step, expense claim save/step, allotment decision, and the
        // seafarer's own allotment request/end), and QA NP-14 the private receipt upload of an expense claim (stage and bytes; the access is an observation).
        // PS-VDR-AN-01 adds 15: device save, applicability, test task, test, preservation task, statement, package, package check, copy, chunk, seal, entry, tug link, review save and decision.
        // STCW-01 adds 9: person credential create/update/submit/renew/cancel/verify, file stage/upload (8 critical) and the file access
        // observation. STCW-02 adds 4 critical: document type create/update/status and the candidate load.
        // UXF-10 adds 4 critical: custom tenant role retire and notification escalation rule create/update/delete.
        // NP-08 adds 2 critical: read-only API key issue and revocation (the /api/v1/public reads are GET only).
        // NP-04 adds 3 crew rest-record writes (signature of a monthly record, A2.3.14 exception request and its second-person decision).
        // NP-10 adds 1: the start of a schedule the server paused (owner, or config.approve for another person's schedule).
        // VDR phases 2-3 add 5: setting propose and decision, automatic intake and its decision (4 critical) and the AI draft summary (observation).
        // REST-BACKEND-20261224 adds 2 critical: the master's authorization to sign rest records on behalf of the master and its revocation (MLC A2.3.12).
        // RAD-007-S1, S2 and S3 each add 4 critical (photo reading, defect and nameplate draft create, ask, confirm, reject).
        // RAD-008-S1 adds 9 critical: remote operation profile draft, retirement and four-eyes approval, a person's event, integration ingestion,
        // intervention open, claim, resolve and hand-over.
        Assert.Equal(811, observed.Count);
        Assert.Equal(764, observed.Count(x => x.IsCritical));
        Assert.Equal(799, S1SecurityContract.CriticalOperationIds.Count);
        Assert.Equal(47, observed.Count(x => !x.IsCritical));
        // Anonymous commands are exactly the explicit identity operations; the only critical one derives its tenant and attribution
        // from the server-located invitation row (Startup S1 gate exemption).
        var anonymous = S1AnonymousIdentityOperations(host.Services);
        Assert.Equal(["ChangeRequiredPassword", "ConfirmSignInTotp", "EnrollSignInTotp", "ForgotPassword", "LdapSignIn",
            "MembershipInvitationAccept", "MembershipInvitationPreview", "PasswordSignIn", "ResetPassword", "SendSignInEmailCode",
            "SupplierPortalInvoice", "SupplierPortalQuote", "SupplierPortalView", "VerifyEmail", "VerifySignInSecondFactor"], anonymous.Select(x => x.OperationId).Order(StringComparer.Ordinal));
        Assert.Equal(["MembershipInvitationAccept"], anonymous.Where(x => x.IsCritical).Select(x => x.OperationId));
        var extra = new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse("/api/v1/unclassified-write"), 0,
            new EndpointMetadataCollection(new HttpMethodMetadata(["POST"]), new AuthorizeAttribute("DirectoryRead")), "unclassified");
        Assert.Throws<InvalidOperationException>(() => S1SecurityContract.ValidateEndpointInventory(endpoints.Append(extra)));
        Assert.Throws<InvalidOperationException>(() => S1SecurityContract.ValidateEndpointInventory(endpoints.Where(x => x != endpoints.First(e =>
            e is RouteEndpoint route && route.RoutePattern.RawText == "/api/v1/companies" &&
            e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains("POST") == true))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task All_current_mutation_routes_deny_anonymous_or_forged_IdP_privileges_without_business_effects(bool forgedClaims)
    {
        await using var baseline = Host(manage: false, read: false, edit: false, scope: false);
        await using var host = baseline.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = forgedClaims ? "S1ForgedClaims" : "DirectorySynthetic";
                options.DefaultChallengeScheme = options.DefaultAuthenticateScheme;
                options.DefaultForbidScheme = options.DefaultAuthenticateScheme;
            }).AddScheme<AuthenticationSchemeOptions, S1ForgedClaimsHandler>("S1ForgedClaims", _ => { })));
        var settings = host.Services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with
        { Permissions = [], RoleReferences = [], TenantWideRead = false, TenantWideManage = false, VesselGrants = [] };
        using var client = Client(host, false);
        var before = await S1BusinessSnapshot();
        var anonymousIdentity = S1AnonymousIdentityOperations(host.Services);
        // IDENTITY-LOCAL-01: anonymous sign-in/recovery/invitation commands are anonymous by design (no 401/403 identity gate); their
        // CSRF, token and rate-limit refusals are covered by the local identity integration tests.
        foreach (var operation in S1SecurityContract.Operations.Where(x => !anonymousIdentity.Contains(x)))
        {
            var path = S1ConcretePath(operation);
            using var request = new HttpRequestMessage(new HttpMethod(operation.Method), path)
            {
                Content = S1AdversarialContent(host.Services, operation,
                    "{\"roles\":[\"administrator\"],\"permissions\":[\"*\"],\"name\":\"untrusted-request-marker\"}")
            };
            request.Headers.Add("X-Correlation-ID", "untrusted-client-correlation");
            using var response = await client.SendAsync(request, Ct);
            S1AssertAuthorizationStatus(operation, forgedClaims ? HttpStatusCode.Forbidden : HttpStatusCode.Unauthorized, response.StatusCode);
            var content = await response.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain("untrusted-request-marker", content);
            Assert.DoesNotContain(seed.Tenants[1].Id.ToString(), content);
            var correlation = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
            Assert.NotEqual("untrusted-client-correlation", correlation);
            Assert.True(Guid.TryParseExact(correlation, "N", out _));
            // Fixture-owned audit connection observes anonymous null-tenant rows
            // and catches incorrectly attributed rows hidden by a tenant filter.
            await using var auditDb = new SecurityEventWriter(new DbContextOptionsBuilder<SecurityEventWriter>()
                .UseNpgsql(postgres.GetConnectionString()).Options);
            var security = await auditDb.Set<SecurityEvent>().AsNoTracking().Where(e => e.CorrelationId == correlation).ToArrayAsync(Ct);
            Assert.NotEmpty(security);
            Assert.All(security, e =>
            {
                Assert.Equal(forgedClaims ? actorId.ToString() : null, e.ActorId);
                Assert.Equal(forgedClaims ? seed.Tenants[0].Id : (Guid?)null, e.TenantId);
                Assert.NotEqual(default, e.OccurredAt);
            });
        }
        S1AssertSameBusinessSnapshot(before, await S1BusinessSnapshot());
    }

    [Fact]
    public async Task Every_current_critical_write_requires_a_real_server_role_even_when_read_scope_is_valid()
    {
        PersonLinks.Off(); // denied probes must persist nothing; the HR link precondition belongs to decisions, which these probes never reach
        await using var host = Host();
        host.Services.GetRequiredService<FederationSettings>().Memberships[0].RoleReferences = [];
        using var client = Client(host); await Token(client);
        var before = await S1BusinessSnapshot();
        var anonymousIdentity = S1AnonymousIdentityOperations(host.Services);
        foreach (var operation in S1SecurityContract.Operations.Where(x => x.IsCritical && !anonymousIdentity.Contains(x)))
        {
            using var request = new HttpRequestMessage(new HttpMethod(operation.Method), S1ConcretePath(operation))
            { Content = S1AdversarialContent(host.Services, operation,
                JsonSerializer.Serialize(new { roles = new[] { "owner" }, roleContext = actorId.ToString() })) };
            using var response = await client.SendAsync(request, Ct);
            S1AssertAuthorizationStatus(operation, HttpStatusCode.Forbidden, response.StatusCode);
            var correlation = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
            await using var db = Db();
            Assert.True(await db.Set<SecurityEvent>().AnyAsync(e => e.CorrelationId == correlation &&
                e.ActorId == actorId.ToString() && e.Result == "Denied", Ct));
        }
        S1AssertSameBusinessSnapshot(before, await S1BusinessSnapshot());
    }

    private static IReadOnlySet<SecurityOperation> S1AnonymousIdentityOperations(IServiceProvider services)
    {
        var routes = services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(route => route.Metadata.GetMetadata<AnonymousIdentityOperation>() != null).ToArray();
        return S1SecurityContract.Operations.Where(operation => routes.Any(route =>
            route.RoutePattern.RawText?.TrimEnd('/') == operation.RoutePattern.TrimEnd('/') &&
            route.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains(operation.Method, StringComparer.Ordinal) == true)).ToHashSet();
    }

    private static StringContent S1AdversarialContent(IServiceProvider services, SecurityOperation operation, string body)
    {
        // Use the real route's advertised media contract so routing selects the
        // authorized endpoint, rather than the framework's media-rejection endpoint.
        // The adversarial body stays unchanged even for a binary media contract.
        var vetted = Assert.Single(S1SecurityContract.Operations, item => item.OperationId == operation.OperationId);
        var candidates = services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Where(route =>
            route.RoutePattern.RawText?.TrimEnd('/') == vetted.RoutePattern.TrimEnd('/') &&
            route.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains(vetted.Method, StringComparer.Ordinal) == true).ToArray();
        Assert.True(candidates.Length == 1,
            $"S1 route {vetted.OperationId}: expected candidate count 1, actual candidate count {candidates.Length}.");
        var endpoint = Assert.Single(candidates);
        var types = endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.ContentTypes;
        var media = types?.FirstOrDefault(x => string.Equals(x, "application/json", StringComparison.OrdinalIgnoreCase))
            ?? types?.FirstOrDefault() ?? "application/json";
        return new StringContent(body, Encoding.UTF8, media);
    }

    private static void S1AssertAuthorizationStatus(SecurityOperation operation, HttpStatusCode expected, HttpStatusCode actual)
    {
        var vetted = Assert.Single(S1SecurityContract.Operations, item => item.OperationId == operation.OperationId);
        Assert.True(expected == actual,
            $"S1 operation {vetted.OperationId}: expected HTTP {(int)expected}, actual HTTP {(int)actual}.");
    }

    private string S1ConcretePath(SecurityOperation operation) => Regex.Replace(operation.RoutePattern,
        @"\{([^}:]+)(?::[^}]+)?\}", match => match.Groups[1].Value switch
        {
            "vessel" => SeedVessel.Id.ToString(),
            "revision" or "personalRevision" => "1",
            "personalKind" => "medical",
            "kind" => "Noon",
            "category" => "crew",
            "action" => operation.Variants.First().RouteValue,
            _ => "10000000-0000-4000-8000-000000000011"
        });

    private async Task<Dictionary<string, byte[]>> S1BusinessSnapshot()
    {
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var tenant in seed.Tenants)
        {
            await using var db = Db(tenant.Id);
            foreach (var entity in db.Model.GetEntityTypes().Where(x => x.FindPrimaryKey() != null &&
                x.ClrType != typeof(SecurityEvent)).OrderBy(x => x.Name, StringComparer.Ordinal))
            {
                var method = typeof(DirectoryWorkspaceTests).GetMethod(nameof(S1HashMappedRows), BindingFlags.Static | BindingFlags.NonPublic)!;
                var digest = await (Task<byte[]>)method.MakeGenericMethod(entity.ClrType).Invoke(null, [db, Ct])!;
                result.Add(tenant.Id + ":" + entity.Name, digest);
            }
        }
        return result;
    }

    private static async Task<byte[]> S1HashMappedRows<TEntity>(PoseidonDbContext db, CancellationToken ct) where TEntity : class
    {
        db.ChangeTracker.Clear();
        var rows = await db.Set<TEntity>().AsTracking().ToArrayAsync(ct);
        var values = rows.Select(row =>
        {
            var mapped = db.Entry(row).Properties.OrderBy(x => x.Metadata.Name, StringComparer.Ordinal)
                .ToDictionary(x => x.Metadata.Name, x => x.CurrentValue, StringComparer.Ordinal);
            return JsonSerializer.Serialize(mapped);
        }).Order(StringComparer.Ordinal);
        // Synthetic fixture values remain in memory. Only a fixed assertion message
        // may leave this method; no private snapshots or value hashes enter reports.
        return SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', values)));
    }

    private static void S1AssertSameBusinessSnapshot(Dictionary<string, byte[]> before, Dictionary<string, byte[]> after)
    {
        Assert.Equal(before.Keys.Order(StringComparer.Ordinal), after.Keys.Order(StringComparer.Ordinal));
        Assert.All(before, pair => Assert.True(CryptographicOperations.FixedTimeEquals(pair.Value, after[pair.Key]),
            "A denied request changed persisted business/audit state."));
    }

    private sealed class S1ForgedClaimsHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity([
                new Claim("iss", "https://directory-test.example"), new Claim("sub", "synthetic"),
                new Claim(ClaimTypes.Role, "administrator"), new Claim("permissions", "*"),
                new Claim("tenant_id", "10000000-0000-4000-8000-000000000099")
            ], Scheme.Name)), Scheme.Name)));
    }
}

public sealed class S1AuditedWriteArchitectureTests
{
    // EF bulk/raw execution and every raw ADO.NET executor (QA M2 on RATE-LIMIT-01: ExecuteReader*/ExecuteScalar* too).
    private static readonly string[] Forbidden = ["ExecuteUpdate", "ExecuteUpdateAsync", "ExecuteDelete", "ExecuteDeleteAsync", "ExecuteSql", "ExecuteSqlAsync",
        "ExecuteSqlRaw", "ExecuteSqlRawAsync", "ExecuteSqlInterpolated", "ExecuteSqlInterpolatedAsync", "ExecuteNonQuery", "ExecuteNonQueryAsync",
        "ExecuteReader", "ExecuteReaderAsync", "ExecuteScalar", "ExecuteScalarAsync"];

    // The only controlled exception (AGENTS.md, RATE-LIMIT-01): technical rate-limit counters, no business/tenant data.
    private static readonly Dictionary<string, string[]> Allowed = new(StringComparer.Ordinal)
    {
        ["Poseidon.Persistence.PostgresRateLimitStore"] = ["ExecuteReaderAsync", "ExecuteNonQueryAsync"]
    };

    [Theory]
    [InlineData(typeof(Startup))]
    [InlineData(typeof(PoseidonDbContext))]
    public void Business_write_assemblies_do_not_reference_unaudited_bulk_or_raw_execution(Type marker)
    {
        var scan = RawExecutionScanner.Scan(marker.Assembly.Location, Forbidden);
        var violations = scan.Calls.Where(c => !(Allowed.TryGetValue(c.Owner, out var names) && names.Contains(c.Member, StringComparer.Ordinal)))
            .Select(c => $"{c.Owner}: {c.Member}").Distinct(StringComparer.Ordinal).ToArray();
        Assert.Empty(violations);
        // Every forbidden name referenced anywhere in the assembly metadata is explained by an allow-listed IL call.
        Assert.Empty(scan.Referenced.Except(scan.Calls.Select(c => c.Member), StringComparer.Ordinal));
    }

    [Fact]
    public void The_guard_detects_a_raw_executor_outside_the_allow_list()
    {
        var scan = RawExecutionScanner.Scan(typeof(S1RawExecutionProbe).Assembly.Location, Forbidden);
        Assert.Contains(scan.Calls, c => c.Owner == typeof(S1RawExecutionProbe).FullName && c.Member == "ExecuteScalarAsync");
        Assert.Contains(scan.Calls, c => c.Owner == typeof(S1RawExecutionProbe).FullName && c.Member == "ExecuteReader");
        Assert.DoesNotContain(scan.Calls, c => Allowed.ContainsKey(c.Owner));
    }
}

// Never executed: a fixture for the guard's negative test (a raw executor in a non-allow-listed type).
internal static class S1RawExecutionProbe
{
    internal static async Task<object?> Probe(System.Data.Common.DbCommand command)
    {
        using var reader = command.ExecuteReader();
        return await command.ExecuteScalarAsync();
    }
}

// Minimal IL call-site scanner: attributes each call/callvirt/newobj/ldftn of a forbidden member to the outermost declaring
// type of the calling method (async/lambda state machines roll up to their user type).
internal static class RawExecutionScanner
{
    private static readonly Dictionary<short, System.Reflection.Emit.OpCode> Codes = typeof(System.Reflection.Emit.OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (System.Reflection.Emit.OpCode)f.GetValue(null)!).ToDictionary(o => o.Value);

    internal sealed record Result((string Owner, string Member)[] Calls, string[] Referenced);

    internal static Result Scan(string path, string[] forbidden)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var md = pe.GetMetadataReader();
        var referenced = md.MemberReferences.Select(h => md.GetString(md.GetMemberReference(h).Name))
            .Where(n => forbidden.Contains(n, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).ToArray();
        var calls = new List<(string, string)>();
        foreach (var th in md.TypeDefinitions)
        {
            var owner = Outermost(md, th);
            foreach (var mh in md.GetTypeDefinition(th).GetMethods())
            {
                var method = md.GetMethodDefinition(mh);
                if (method.RelativeVirtualAddress == 0) continue;
                var il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILReader();
                while (il.RemainingBytes > 0)
                {
                    short value = il.ReadByte();
                    if (value == 0xFE) value = unchecked((short)(0xFE00 | il.ReadByte()));
                    var op = Codes[value];
                    switch (op.OperandType)
                    {
                        case System.Reflection.Emit.OperandType.InlineNone: break;
                        case System.Reflection.Emit.OperandType.ShortInlineBrTarget or System.Reflection.Emit.OperandType.ShortInlineI or System.Reflection.Emit.OperandType.ShortInlineVar:
                            il.ReadByte(); break;
                        case System.Reflection.Emit.OperandType.InlineVar: il.ReadInt16(); break;
                        case System.Reflection.Emit.OperandType.InlineI8 or System.Reflection.Emit.OperandType.InlineR: il.ReadInt64(); break;
                        case System.Reflection.Emit.OperandType.InlineSwitch:
                            var count = il.ReadInt32();
                            for (var i = 0; i < count; i++) il.ReadInt32();
                            break;
                        case System.Reflection.Emit.OperandType.InlineMethod:
                            var handle = System.Reflection.Metadata.Ecma335.MetadataTokens.EntityHandle(il.ReadInt32());
                            var name = handle.Kind switch
                            {
                                HandleKind.MemberReference => md.GetString(md.GetMemberReference((MemberReferenceHandle)handle).Name),
                                HandleKind.MethodDefinition => md.GetString(md.GetMethodDefinition((MethodDefinitionHandle)handle).Name),
                                HandleKind.MethodSpecification => Spec(md, (MethodSpecificationHandle)handle),
                                _ => null
                            };
                            if (name != null && forbidden.Contains(name, StringComparer.Ordinal)) calls.Add((owner, name));
                            break;
                        default: il.ReadInt32(); break;
                    }
                }
            }
        }
        return new(calls.Distinct().ToArray(), referenced);
    }

    private static string? Spec(MetadataReader md, MethodSpecificationHandle handle)
    {
        var method = md.GetMethodSpecification(handle).Method;
        return method.Kind switch
        {
            HandleKind.MemberReference => md.GetString(md.GetMemberReference((MemberReferenceHandle)method).Name),
            HandleKind.MethodDefinition => md.GetString(md.GetMethodDefinition((MethodDefinitionHandle)method).Name),
            _ => null
        };
    }

    private static string Outermost(MetadataReader md, TypeDefinitionHandle handle)
    {
        var type = md.GetTypeDefinition(handle);
        while (!type.GetDeclaringType().IsNil) type = md.GetTypeDefinition(type.GetDeclaringType());
        var ns = md.GetString(type.Namespace);
        return (ns.Length > 0 ? ns + "." : "") + md.GetString(type.Name);
    }
}
