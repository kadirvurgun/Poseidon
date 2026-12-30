using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed class Startup(IConfiguration configuration, IWebHostEnvironment hostEnvironment)
{
    public void ConfigureServices(IServiceCollection services)
    {
        // The generic host completes application configuration before invoking Startup.
        // OIDC scheme registration and membership resolution must share that final configuration.
        // PLAN-1511-5803: first startup filter = outermost; validates the endpoint profile registry
        // against the mapped endpoints after the whole pipeline is configured (fail closed).
        services.AddTransient<IStartupFilter, EndpointProfiles.StartupValidation>();
        services.AddRouting();
        // Numeric wire values remain numbers; do not advertise implicit string coercion.
        services.ConfigureHttpJsonOptions(options => options.SerializerOptions.NumberHandling =
            System.Text.Json.Serialization.JsonNumberHandling.Strict);
        // INVITE-RATELIMIT-FOLLOWUPS L2: DataProtection:KeyDirectory persists one shared key ring (operator configuration).
        var dataProtection = services.AddPoseidonDataProtection(configuration);
        services.AddCertificateExtraction(configuration);
        services.AddSingleton(configuration.GetSection("TugPlanning").Get<TugPlanningPolicy>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddAiTranslation(); // UXF-02: "AI ile çevir" of definition texts (uses the Copilot service settings)
        // S11 WP-B DEV-072: operator retention configuration; unset = no pilot telemetry is collected.
        services.AddSingleton(configuration.GetSection("PilotTelemetry").Get<PilotTelemetrySettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        // RATE-LIMIT-01: shared (PostgreSQL) or in-process technical rate limiting for invitation and pilot telemetry.
        services.AddSharedRateLimiting(configuration, hostEnvironment);
        services.AddCopilot(configuration);
        services.AddPhotoReading(configuration); // RAD-007-S1: meter photo reading drafts (uses the Copilot service settings)
        // Pilot program kit: absent operator retention configuration leaves pilot feedback capture unavailable.
        services.AddSingleton(configuration.GetSection("PilotProgram").Get<PilotProgramSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton<IProfileFreshnessPolicySource, UnconfiguredProfileFreshnessPolicy>();
        services.AddSingleton<IMocImpactSource, RecordedMocImpactSource>(); // 50.01 Rev3 s14: the recorded assessment with the approved company method
        // DEV-056 x DEV-054/DEV-110 (S8 integration): real WorkOrder state and spare gap sources, registered
        // before the UNKNOWN fallbacks below. A denied/unavailable source still answers UNKNOWN / ACCESS_REQUIRED.
        services.AddSingleton<IPmsWorkOrderStateSource, WorkOrderExecutionPmsSource>();
        services.AddSingleton<IPmsSpareGapSource, CriticalSparePmsSource>();
        // Fallbacks (kept for hosts that remove the real sources): answer UNKNOWN, never zero or healthy.
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton<IPmsWorkOrderStateSource, UnavailablePmsWorkOrderStateSource>(services);
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton<IPmsSpareGapSource, UnavailablePmsSpareGapSource>(services);
        // 63.02 s5 and s9-14: addresses and secret names an operator allows, and the worker that carries out runs of approved connectors.
        var integrationTestPartner = IntegrationTestPartner.Enabled(configuration, hostEnvironment);
        services.AddSingleton(IntegrationEndpointPolicies.Load(configuration, integrationTestPartner));
        services.AddSingleton(IntegrationSecrets.Load(configuration));
        services.AddSingleton(configuration.GetSection("Integration:Runtime").Get<IntegrationRuntimeSettings>() ?? new());
        services.AddSingleton(sp => new IntegrationGate(sp.GetRequiredService<IntegrationEndpointPolicies>(), sp.GetRequiredService<IntegrationSecrets>(), sp.GetRequiredService<IntegrationRuntimeSettings>(), integrationTestPartner));
        services.AddSingleton<IIntegrationTransport>(sp => new IntegrationTransport(integrationTestPartner, sp.GetRequiredService<ILogger<IntegrationTransport>>()));
        services.AddSingleton(sp => ActivatorUtilities.CreateInstance<IntegrationRunWorker>(sp));
        services.AddHostedService(sp => sp.GetRequiredService<IntegrationRunWorker>());
        // UXF-05 integration profiles: SSRF-guarded connection test and the webhook delivery of INTEGRATION_RUN_FINISHED (Integration:Profiles).
        services.AddSingleton(configuration.GetSection("Integration:Profiles").Get<IntegrationProfileSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton<IIntegrationProfileTransport>(sp => new IntegrationProfileTransport(sp.GetRequiredService<IntegrationProfileSettings>(), sp.GetRequiredService<ILogger<IntegrationProfileTransport>>()));
        services.AddSingleton(sp => ActivatorUtilities.CreateInstance<IntegrationProfileDeliveryWorker>(sp));
        services.AddHostedService(sp => sp.GetRequiredService<IntegrationProfileDeliveryWorker>());
        // NP-08 public read API limits (PublicApi:MaxKeyDays, PublicApi:RequestsPerMinute) and NP-15 AIS provider/map settings (Ais:*; none by default).
        var publicApi = configuration.GetSection("PublicApi").Get<PublicApiSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new(); publicApi.Validate();
        services.AddSingleton(publicApi);
        services.AddSingleton<PublicApiLimiter>();
        var ais = configuration.GetSection("Ais").Get<AisSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new(); ais.Validate();
        services.AddSingleton(ais);
        services.AddSingleton<IAisProvider>(sp => ais.Configured ? new CachingAisProvider(new HttpJsonAisProvider(ais, new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }), sp.GetRequiredService<TimeProvider>()) : new NotConfiguredAisProvider());
        services.AddSingleton(configuration.GetSection("Notifications").Get<NotificationSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddScoped<NotificationEngine>();
        services.AddSingleton(configuration.GetSection("DailyOffline").Get<DailyOfflineSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        // DEV-057: absent operator configuration leaves work order offline capture unavailable.
        services.AddSingleton(configuration.GetSection("WorkOrderOffline").Get<WorkOrderOfflineSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton<IWorkOrderStateSource, WorkOrderStateReader>();
        // S9 WP-B DEV-060: absent operator configuration leaves safety-event offline capture unavailable.
        services.AddSingleton(configuration.GetSection("SafetyEventOffline").Get<SafetyEventOfflineSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton(configuration.GetSection("TugOperationsOffline").Get<TugOperationsOfflineSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new()); // S10 WP-B DEV-092
        services.AddSingleton<ISafetyEventBlockerSource, SafetyEventBlockerSource>();
        // S10 WP-A DEV-065: read-only data trust contract for readiness consumers.
        services.AddSingleton<IDataTrustSignalSource, DataTrustSignalSource>();
        // S10 WP-C DEV-066: absent operator configuration leaves certificate renewal offline drafts unavailable.
        services.AddSingleton(configuration.GetSection("CertificateRenewalOffline").Get<CertificateRenewalOfflineSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton(configuration.GetSection("PermitToWorkOffline").Get<PermitToWorkOfflineSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        // OFF-06: absent operator configuration leaves risk assessment offline drafts unavailable.
        services.AddSingleton(configuration.GetSection("RiskAssessmentOffline").Get<RiskAssessmentOfflineSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        // OFF-09: per-request reader of the tenant's APPROVED offline policy setting (restricts the operator policies above, never widens them).
        services.AddScoped<OfflineTenantPolicySource>();
        // S11 WP-D DEV-075: one reader per pilot gate. Not-yet-integrated owners stay DEFERRED (never PASS).
        foreach (var deferred in DeferredPilotGateSource.Defaults()) services.AddSingleton(deferred);
        services.AddSingleton<IPilotGateSource>(new UatPilotGateSource(Poseidon.Domain.UatScenarioCatalog.Ship));
        services.AddSingleton<IPilotGateSource>(new UatPilotGateSource(Poseidon.Domain.UatScenarioCatalog.Tug));
        services.AddSingleton<IPilotGateSource, SupportPilotGateSource>();
        services.AddSingleton<IPilotGateSource, RegulatoryReviewPilotGateSource>(); // S11 WP-C DEV-073/093
        services.AddSingleton<IPilotGateSource, DataReconciliationPilotGateSource>(); // S11 WP-A DEV-070
        services.AddSingleton<IPilotP0Source, UatBlockerP0Source>();
        services.AddSingleton<ISpareGapSource, SpareGapReader>();
        services.AddSingleton(configuration.GetSection("NotificationScheduler").Get<NotificationSchedulerSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton<NotificationServiceContexts>();
        services.AddSingleton<NotificationScheduler>();
        services.AddHostedService(sp => sp.GetRequiredService<NotificationScheduler>());
        // USER-ADMIN-03: invitation e-mail outbox. Absent/invalid operator configuration = NOT_CONFIGURED (copy link only).
        // INVITE-RATELIMIT-FOLLOWUPS N3: Enabled with an invalid configuration or an unresolvable credential stops startup.
        // L2: enabled outside Development/Test it also requires the persisted Data Protection key ring.
        DataProtectionRuntime.RequirePersistedKeysForInvitationEmail(services.AddInvitationDeliverySettings(configuration), dataProtection, hostEnvironment);
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton<IInvitationMailer>(services,
            sp => new SmtpInvitationMailer(sp.GetRequiredService<InvitationDeliverySettings>(), sp.GetRequiredService<ILogger<SmtpInvitationMailer>>()));
        services.AddSingleton<InvitationPayloadProtection>();
        services.AddSingleton<InvitationDeliveryDispatcher>();
        services.AddHostedService(sp => sp.GetRequiredService<InvitationDeliveryDispatcher>());
        // IDENTITY-LOCAL-01: identity mail outbox (verification, reset, e-mail code, security notices) over the same SMTP settings.
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton<IIdentityMailTransport>(services,
            sp => new SmtpIdentityMailTransport(sp.GetRequiredService<InvitationDeliverySettings>(), sp.GetRequiredService<ILogger<SmtpIdentityMailTransport>>()));
        services.AddSingleton<IdentityMailDispatcher>();
        services.AddHostedService(sp => sp.GetRequiredService<IdentityMailDispatcher>());
        // NP-03: reminders of due dates (company rules) and their outbox over the same SMTP settings. A further channel is one more INoticeChannel.
        services.AddSingleton((configuration.GetSection("DueNotices").Get<DueNoticeSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new()).Validated());
        services.AddSingleton<DueNoticeDatabase>();
        services.AddSingleton<DueNoticeHealth>();
        services.AddSingleton<NoticePayloadProtection>();
        services.AddSingleton<INoticeChannel, EmailNoticeChannel>();
        services.AddSingleton<DueNoticeEvaluator>();
        services.AddHostedService(sp => sp.GetRequiredService<DueNoticeEvaluator>());
        // RAD-008-S2: delayed openings, overdue notices and company-rule escalation of the remote operation intervention queue.
        services.AddSingleton((configuration.GetSection("RemoteOperations:Monitor").Get<RemoteOperationMonitorSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new()).Validated());
        services.AddSingleton<RemoteOperationMonitor>();
        services.AddHostedService(sp => sp.GetRequiredService<RemoteOperationMonitor>());
        services.AddSingleton<NoticeDeliveryDispatcher>();
        services.AddHostedService(sp => sp.GetRequiredService<NoticeDeliveryDispatcher>());
        // NP-10: scheduled reports produced on the server's clock with the owner's current rights, and their e-mail over the same SMTP settings.
        services.AddSingleton((configuration.GetSection("ReportSchedules").Get<ReportScheduleSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new()).Validated());
        services.AddSingleton<ReportScheduleWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<ReportScheduleWorker>());
        // NP-07: web push over VAPID. Without keys it is NOT_CONFIGURED; the private key comes from an operator secret reference only.
        services.AddSingleton(WebPushVapid.From(configuration.GetSection("WebPush").Get<WebPushSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new(), Environment.GetEnvironmentVariable));
        WebPushSender.Register(services);
        services.AddSingleton<WebPushSender>();
        services.AddSingleton<PushSubscriptionProtection>();
        services.AddSingleton<WebPushDevices>();
        services.AddSingleton<INoticeChannel, WebPushNoticeChannel>();
        services.AddSingleton<PushInboxDispatcher>();
        services.AddHostedService(sp => sp.GetRequiredService<PushInboxDispatcher>());
        // 54.03: moves open workflow runs to the decisions their modules recorded. It gives no decision itself.
        services.AddSingleton(configuration.GetSection("Workflow").Get<WorkflowRuntimeSettings>() ?? new());
        services.AddSingleton<WorkflowRunWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<WorkflowRunWorker>());
        services.AddSingleton(configuration.GetSection("OfflineApplication").Get<OfflineApplicationPolicy>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton(configuration.GetSection("CrewPositionPolicy").Get<CrewPositionPolicy>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton(configuration.GetSection("CrewIdentityPolicy").Get<CrewIdentityPolicy>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton(configuration.GetSection("CrewProfilePolicy").Get<CrewProfilePolicy>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton<CrewProfileProtection>();
        services.AddSingleton(configuration.GetSection("MaintenanceObservations").Get<MaintenanceObservationSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton(configuration.GetSection("CrewAssignmentPolicy").Get<CrewAssignmentPolicy>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton(configuration.GetSection("SecureFiles").Get<SecureFileSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        services.AddSingleton<LocalFileObjects>();
        services.AddSingleton<FileObjects>();
        // SEC-HARDEN-FILES (F07-01): scheduled reconciliation of abandoned upload attempts and their bytes.
        services.AddSingleton(sp => ActivatorUtilities.CreateInstance<FileReconciliationWorker>(sp));
        services.AddHostedService(sp => sp.GetRequiredService<FileReconciliationWorker>());
        services.AddScoped<IQualifiedInputRuntime, QualifiedInputRuntime>();
        services.AddDailyReferenceReaders();
        services.AddSingleton<ClamdScanner>();
        services.AddSingleton<FileCapabilities>();
        // S9 WP-C DEV-062: local-only speech; no engine ships, so the default provider is explicitly unavailable.
        services.AddSingleton(configuration.GetSection("SpeechTranscription").Get<SpeechTranscriptionSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new());
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton<ISpeechTranscriptionProvider, UnavailableSpeechTranscriptionProvider>(services);
        services.AddSingleton<SpeechAttestations>();
        services.AddFoundationIdentity(configuration, hostEnvironment);
        services.AddExternalIdentity(configuration); // IDENTITY-LOCAL-01 WP-C
        services.AddScoped<SecurityAudit>();
        // S7 WP-A: advisory crew eligibility (stable consumer contract ICrewEligibilityEvaluator).
        services.AddScoped<ICrewWorkRestSource, LedgerCrewWorkRestSource>();
        services.AddScoped<CrewEligibilityEvaluator>();
        services.AddScoped<ICrewEligibilityEvaluator>(sp => sp.GetRequiredService<CrewEligibilityEvaluator>());
        // RAD-004: six-factor assignment suitability (read model and the completion gate of the crew command).
        services.AddScoped<ICrewAssignmentSuitability, CrewAssignmentSuitabilityReader>();
        // S7 integration: WP-B tug crew readiness (DEV-086) reads the WP-A engine; advisory only, UNKNOWN never PASS.
        services.AddScoped<ITugCrewCompetenceSource, CrewEligibilityTugCompetenceSource>();
        services.AddScoped<ITugWeatherSource, RecordedTugWeatherSource>();
        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, DirectoryAuthorizationResultHandler>();
        services.AddHttpContextAccessor();
        services.AddScoped(sp =>
        {
            var http = sp.GetRequiredService<IHttpContextAccessor>().HttpContext!;
            var actor = sp.GetRequiredService<ActorResolver>().Resolve(http.User) ?? throw new UnauthorizedAccessException();
            var connection = OperatorSecretReferences.Database(configuration, hostEnvironment);
            if (string.IsNullOrWhiteSpace(connection)) throw new AuditUnavailableException();
            var failures = new DatabaseFailureInterceptor(http, sp.GetRequiredService<ILoggerFactory>().CreateLogger(DatabaseFailureObservation.Category));
            return new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).AddInterceptors(failures).Options,
                actor.TenantId, new ActorContext(actor.Id.ToString(), "User", http.TraceIdentifier, actor.AuditCapabilities, "WebCommand", actor.RoleContext,
                    S1SecurityContract.Command(http)), qualifiedInputs: sp.GetRequiredService<IQualifiedInputRuntime>(), timeProvider: sp.GetRequiredService<TimeProvider>());
        });
        services.AddProblemDetails();
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Servers = [];
                return Task.CompletedTask;
            });
            // PLAN-1511-5803: each operation advertises its single registered transport profile.
            EndpointProfiles.AddOpenApiProfiles(options);
        });
    }

    public void Configure(IApplicationBuilder app, IWebHostEnvironment environment)
    {
        app.UseExceptionHandler();
        app.UseMiddleware<ApiRequestTelemetry>();
        app.Use(async (context, next) =>
        {
            context.TraceIdentifier = Guid.NewGuid().ToString("N");
            context.Response.Headers["X-Correlation-ID"] = context.TraceIdentifier;
            // Public diagnostics contain no tenant/user context and must not be cached.
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            // USER-ADMIN-02 (QA N1): no URL (path, query or fragment-derived state) ever leaves in a Referer header. The
            // OIDC code flow (state/nonce/PKCE via cookies and parameters) does not rely on Referer.
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            // SEC-HARDENING-20261225: API responses are data, never a document: nothing may render, frame, open or embed them
            // cross-origin. Endpoints that serve a document-like body (the avatar image) set their own stricter policy.
            if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/health"))
                SecurityHeaders.ApplyApi(context.Response.Headers);
            try
            {
                await next(context);
                if (context.Response.StatusCode is 401 or 403)
                    await context.RequestServices.GetRequiredService<SecurityAudit>().TryWriteAsync(context, "AccessDenied",
                        context.Response.StatusCode == 401 ? "Unauthenticated" : "Denied");
            }
            catch (BadHttpRequestException exception) when (exception.StatusCode == 400)
            {
                if (context.Response.HasStarted) throw;
                try {
                    await context.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(context, "RequestValidation", "invalid_request");
                    context.Response.StatusCode = 400;
                    await context.Response.WriteAsJsonAsync(new { code = "invalid_request", correlationId = context.TraceIdentifier });
                } catch (AuditUnavailableException) {
                    context.Response.StatusCode = 503;
                    await context.Response.WriteAsJsonAsync(new { code = "service_unavailable", correlationId = context.TraceIdentifier });
                }
            }
            catch (RecordCancelledException exception)
            {
                // UX-OPS-REMOVE: the audited SaveChanges refused a step on a cancelled record; nothing was written.
                if (context.Response.HasStarted) throw;
                try
                {
                    await context.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(context, "AccessDenied", Poseidon.Domain.RecordCancellationPolicy.Already, resourceId: exception.RecordId);
                    await Results.Problem(statusCode: 409, title: Poseidon.Domain.RecordCancellationPolicy.Already, extensions: new Dictionary<string, object?>
                        { ["code"] = Poseidon.Domain.RecordCancellationPolicy.Already, ["correlationId"] = context.TraceIdentifier }).ExecuteAsync(context);
                }
                catch (AuditUnavailableException)
                {
                    context.Response.StatusCode = 503;
                    await context.Response.WriteAsJsonAsync(new { code = "service_unavailable", correlationId = context.TraceIdentifier });
                }
            }
            catch (VesselRetiredException exception)
            {
                // B1: the audited SaveChanges refused a new record on a retired vessel; nothing was written (the unit of work and any
                // open transaction are discarded with the request). One fixed refusal code, attributed and audited like a denial.
                if (context.Response.HasStarted) throw;
                try
                {
                    await context.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(context, "AccessDenied",
                        Poseidon.Domain.VesselRegistryPolicy.RetiredRefusal, resourceId: exception.VesselId);
                    await Results.Problem(statusCode: 409, title: Poseidon.Domain.VesselRegistryPolicy.RetiredRefusal, extensions: new Dictionary<string, object?>
                        { ["code"] = Poseidon.Domain.VesselRegistryPolicy.RetiredRefusal, ["correlationId"] = context.TraceIdentifier }).ExecuteAsync(context);
                }
                catch (AuditUnavailableException)
                {
                    context.Response.StatusCode = 503;
                    await context.Response.WriteAsJsonAsync(new { code = "service_unavailable", correlationId = context.TraceIdentifier });
                }
            }
            catch (Exception exception) when (exception is AuditUnavailableException or Npgsql.NpgsqlException or System.Security.Cryptography.CryptographicException)
            {
                if (context.Response.HasStarted) throw;
                context.Response.StatusCode = 503;
                await context.Response.WriteAsJsonAsync(new { code = "service_unavailable", correlationId = context.TraceIdentifier });
            }
        });
        app.UseRouting();
        app.UseAuthentication();
        // PLAN-1511-5202: persisted suspension/revocation is re-checked on every request.
        app.UseMiddleware<MembershipSessionGate>();
        // IDENTITY-LOCAL-01: server session row (revocation, absolute end) and the read-only impersonated session.
        app.UseMiddleware<UserSessionGate>();
        app.UseAuthorization();
        app.Use(async (context, next) =>
        {
            var observationActor = context.RequestServices.GetRequiredService<ActorResolver>().Resolve(context.User);
            if (observationActor != null) context.Items[OperationalHealthObservations.TenantItem] = observationActor.TenantId;
            var operation = S1SecurityContract.Match(context);
            if (operation?.IsCritical == true)
            {
                var actors = context.RequestServices.GetRequiredService<ActorResolver>();
                var actor = actors.Resolve(context.User);
                // IDENTITY-LOCAL-01: sign-in, recovery, verification and invitation acceptance run WITHOUT an actor. Their tenant
                // and write attribution are server-derived by the handler from a located credential, token or invitation row.
                var anonymousIdentity = context.GetEndpoint()?.Metadata.GetMetadata<AnonymousIdentityOperation>() != null;
                if (actor?.HasWriteAttribution != true && !anonymousIdentity)
                {
                    await context.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(context,
                        operation.DenialAction, actor == null ? "Unauthenticated" : "Denied");
                    var code = actor == null ? "authentication_required" : "permission_denied";
                    await Results.Problem(statusCode: actor == null ? 401 : 403, title: code,
                        extensions: new Dictionary<string, object?> { ["code"] = code, ["correlationId"] = context.TraceIdentifier }).ExecuteAsync(context);
                    return;
                }
            }
            await next(context);
        });
        app.Use(async (context, next) => {
            await next(context);
            // Invalid JSON/binding can end before the command handler. Record fixed metadata only.
            var name = context.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IEndpointNameMetadata>()?.EndpointName;
            if (context.Response.StatusCode == 400 && !context.Items.ContainsKey("TechnicalActionObserved") && name != null &&
                (name.StartsWith("Equipment", StringComparison.Ordinal) || name.StartsWith("Maintenance", StringComparison.Ordinal)))
                await context.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(context,
                    name.StartsWith("Equipment", StringComparison.Ordinal) ? "EquipmentSave" : "MaintenanceSave", "validation_failed");
        });
        var labAssets = configuration["DevelopmentLab:WebRoot"];
        if (!string.IsNullOrEmpty(labAssets))
        {
            if (!environment.IsDevelopment()) throw new InvalidOperationException("Lab assets require Development.");
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(labAssets) });
            app.UseStaticFiles(new StaticFileOptions { FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(labAssets) });
        }
        app.UseEndpoints(endpoints =>
        {
            endpoints.MapFoundation();
            endpoints.MapLocalIdentity(); // IDENTITY-LOCAL-01 WP-B sign-in, MFA, recovery, sessions, impersonation
            endpoints.MapExternalIdentity(); // IDENTITY-LOCAL-01 WP-C
            endpoints.MapRegulatoryDrafts();
            endpoints.MapVesselProfileFields();
            endpoints.MapCriticalStates();
            endpoints.MapRegulatoryRegister();
            endpoints.MapRequirements();
            endpoints.MapLifecycleApplicability();
            // RAD-012: emission regulation applicability (read-only candidate view on the same engine).
            endpoints.MapEmissionApplicability();
            endpoints.MapRegulatoryQualifications();
            endpoints.MapControlEvidence();
            endpoints.MapComplianceWorkspaces();
            endpoints.MapApplicabilityOverrides();
            endpoints.MapHumanReviews();
            endpoints.MapAuditReady();
            endpoints.MapToday();
            endpoints.MapMetrics();
            endpoints.MapCommandDashboards(); // SCREENS-COMMAND 13.05 screens 5-14, 68, 126
            endpoints.MapRegulatoryScreens(); // SCREENS-COMPLIANCE-1 13.05 compliance, code library and change screens
            endpoints.MapExecutiveDashboard(); // SCREENS-REPORTS 13.05 executive-dashboard
            endpoints.MapStandardReports(); // SCREENS-REPORTS 55.01 RPT 01/04
            endpoints.MapSystemHealth();
            endpoints.MapNotifications();
            endpoints.MapInboxNotices(); // UAT4-NOTIFY own in-app notices (58.01 PL-S08)
            endpoints.MapWebPush(); // NP-07 own web push devices
            endpoints.MapDueNotices(); // NP-03 reminder rules, delivery status and own channel preferences
            endpoints.MapVdr(); // PS-VDR-AN-01 VDR preservation, package integrity, manoeuvre timeline and review (Phase 1)
            endpoints.MapDailyOperations();
            endpoints.MapCertificates();
            endpoints.MapCertificateRenewals();
            endpoints.MapPreSurveyChecklists();
            endpoints.MapSurveyPlanner();
            endpoints.MapCertificateExtraction();
            endpoints.MapCertificateAssertions();
            endpoints.MapShipOperations();
            endpoints.MapDailyOperationOrigins();
            endpoints.MapDailyOffline();
            endpoints.MapDailyReviews();
            endpoints.MapDailyReferences();
            endpoints.MapRecordReferences();
            endpoints.MapDailyEngineReferences();
            endpoints.MapAuditHistory();
            endpoints.MapUsageHealth();
            endpoints.MapSecureFiles();
            endpoints.MapDocuments();
            endpoints.MapControlledDocuments();
            endpoints.MapCrew();
            endpoints.MapOfflineApplication();
            endpoints.MapSyncOperations();
            endpoints.MapSyncConflictCenter();
            endpoints.MapCrewPersonalProfiles();
            endpoints.MapCrewSelection();
            endpoints.MapCredentials();
            endpoints.MapCrewCompliance();
            endpoints.MapCrewCertificateOffline();
            endpoints.MapCompetencePool();
            endpoints.MapCrewPlanning();
            endpoints.MapCrewAssignmentSuitability();
            endpoints.MapCrewWorkRest();
            endpoints.MapCrewRestRecords();
            endpoints.MapWatchHandovers(); // SCREENS-VOYAGE
            endpoints.MapRecordCancellations(); // UX-OPS-REMOVE
            endpoints.MapVoyages();
            endpoints.MapShipRecords();
            endpoints.MapPermitsToWork();
            endpoints.MapSimopsReviews();
            endpoints.MapArrivalAssessments();
            endpoints.MapCyberAssets(); // SCREENS-CYBER 63.06, 13.05 screens 20, 120-122
            endpoints.MapCyberControls();
            endpoints.MapCyberIncidents();
            endpoints.MapCyberRestoreTests();
            endpoints.MapCyberResilience(); // RAD-003-B fleet restore tests and resilience overview
            endpoints.MapCargoCases(); // SCREENS-CARGO 62.03, 61.02 section 17
            endpoints.MapImports();
            endpoints.MapLegacyCrewImports();
            endpoints.MapTechnical();
            endpoints.MapDefects();
            endpoints.MapDefectAssetContexts();
            endpoints.MapWorkOrders();
            endpoints.MapWorkOrderExecution();
            endpoints.MapWorkOrderOffline();
            endpoints.MapCriticalSpares();
            endpoints.MapWorkOrderPlanOrigins();
            endpoints.MapOperationalDowntime();
            endpoints.MapDowntimeOrigins();
            endpoints.MapRiskAssessments();
            endpoints.MapRiskTemplates();
            endpoints.MapSafetyEvents();
            endpoints.MapSafetyInvestigations();
            endpoints.MapSafetyEventFiles();
            endpoints.MapSafetyRecords();
            endpoints.MapTugWeather();
            ReadinessEasing.Map(endpoints);
            endpoints.MapSmsReviews();
            endpoints.MapEmissions();
            endpoints.MapCrewAppraisals();
            endpoints.MapCrewSelfService();
            endpoints.MapRiskStarters();
            endpoints.MapSafetyEventOffline();
            // S10 WP-A DEV-064 / DEV-065 / DEV-113.
            endpoints.MapAuditPacks();
            endpoints.MapDataTrust();
            endpoints.MapIndustryAssurance();
            endpoints.MapCertificateRenewalOffline(); // S10 WP-C DEV-066
            endpoints.MapPermitToWorkOffline(); // OFF-05 RAD-001-AC2
            endpoints.MapRiskAssessmentOffline(); // OFF-06 RAD-001-AC3
            endpoints.MapOfflinePolicySettings(); // OFF-09 offline policies as a customer setting
            endpoints.MapDefectLifecycle();
            endpoints.MapServiceReports();
            endpoints.MapVoiceEventDrafts();
            endpoints.MapPmsCommandCenter();
            endpoints.MapTechnicalScreens();
            endpoints.MapTechnicalFleetLists();
            endpoints.MapPeopleFleetLists();
            endpoints.MapMaintenanceJobs();
            endpoints.MapSafetyWork(); // 13.05 safety, risk and emergency screens (read-only)
            endpoints.MapSafetyRegister(); // UAT5 design 004: one read-only list across the safety record types
            endpoints.MapManagementOfChange(); // 50.01 Rev3 s14-15
            endpoints.MapSafetyCulture(); // 61.01 s14 and s43-44: learning cards and the three fixed measures
            endpoints.MapCustomerValue(); // 63.05: measured values of the company with their starting value
            endpoints.MapCopilot(); // 17.01, 60.03: questions about readable records; nothing is stored
            endpoints.MapCompanyRules(); // company rules that open the steps of 50.01 s14, 60.01 s8 and 63.04 s23
            endpoints.MapTenantDefinitions(); // v6 system-lookups and dynamic-fields
            endpoints.MapReportDesigns(); // v6 report-builder, saved-reports, scheduled-reports
            endpoints.MapTenantBranding(); // v6 system-branding
            endpoints.MapAiTranslation(); // UXF-02: tenant switch ai.translation.enabled and tr/en translation of definition texts
            endpoints.MapManagementReviews(); // 63.04 s4-10
            endpoints.MapIntegrationDefinitions(); // 63.02 s3-7
            endpoints.MapIntegrationRuns(); // 63.02 s9-14
            endpoints.MapIntegrationProfiles(); // UXF-05 integration profiles
            endpoints.MapNotificationEscalationRules(); // UXF-10 notification escalation rule definitions
            endpoints.MapPublicApiKeys(); // NP-08 API keys and ERP mapping templates
            endpoints.MapPublicApi(); // NP-08 read-only public API (API key scheme)
            endpoints.MapAis(); // NP-15 AIS position and map
            endpoints.MapRecommendations(); // 17.01 s34
            endpoints.MapRecognition(); // 57.01
            endpoints.MapReward(); // 57.01 Rev3 reward and incentive
            endpoints.MapIdeas(); // v6 IDEA-01..07
            endpoints.MapSuppliers(); endpoints.MapStock(); endpoints.MapSupplyChoices(); endpoints.MapPurchaseRequisitions(); endpoints.MapPurchaseRfqs(); endpoints.MapPurchaseOrders(); endpoints.MapPurchaseLimits(); // NP-12
            endpoints.MapFinanceSettings(); endpoints.MapBudgets(); endpoints.MapInvoices(); endpoints.MapSupplierPortal(); // NP-13
            endpoints.MapWageScales(); endpoints.MapPayrollStatements(); endpoints.MapExpenseClaims(); endpoints.MapPayrollSelfService(); // NP-14
            endpoints.MapRiskReviews(); // v6 RISK-01..07
            endpoints.MapWorkflows(); // 54.03: steps, texts, company settings and runs
            endpoints.MapSafetyInsight();
            endpoints.MapDepartureReadiness(); // S9 WP-A DEV-058/059
            endpoints.MapRegulatoryReviews(); // S11 WP-C DEV-073/093
            endpoints.MapMaintenanceObservations();
            endpoints.MapMeasurementPoints();
            endpoints.MapPhotoReadings();
            endpoints.MapPhotoDefects(); // RAD-007-S2
            endpoints.MapPhotoNameplates(); // RAD-007-S3
            endpoints.MapRemoteOperations(); // RAD-008-S1
            endpoints.MapMaintenancePostponements();
            endpoints.MapTug();
            endpoints.MapDrydock(); // S9 WP-D DEV-111
            endpoints.MapTugOperationsOffline(); // S10 WP-B DEV-092
            endpoints.MapTugOperationHistory(); // S10 WP-B DEV-091
            endpoints.MapPilotMetrics(); // S11 WP-B DEV-072
            endpoints.MapUat(); // S11 WP-D DEV-074/094
            endpoints.MapPilotGate(); // S11 WP-D DEV-075
            endpoints.MapPilotPrograms(); // Pilot kit DEV-076/077/078/079/095/096/121
            endpoints.MapParameters();
            endpoints.MapHr();
            endpoints.MapMemberships();
            // IDENTITY-LOCAL-01 WP-D: account profile, identity administration, user groups, tenancy.
            endpoints.MapAccountProfile();
            endpoints.MapIdentityAdministration();
            endpoints.MapUserGroups();
            endpoints.MapPlatformTenancy();
            endpoints.MapAccountPersonLabels(); // UAT5-SCREENS-20261207
            endpoints.MapImportReconciliation(); // S11 WP-A DEV-070
            endpoints.MapGet("/health/live", () => Results.Text("alive"))
                .WithName("GetLiveness")
                .WithSummary("Process liveness only; does not indicate database or operational readiness.");

            endpoints.MapGet("/api/v1/system/status", () => TypedResults.Ok(new SystemStatus("poseidon", "available")))
                .WithName("GetSystemStatus")
                .WithSummary("Public technical connectivity check. No business data or safety approval.");

            if (environment.IsDevelopment()) endpoints.MapOpenApi();
            if (environment.IsDevelopment() && !string.IsNullOrEmpty(labAssets))
            {
                endpoints.MapFallbackToFile("/app/{*path:nonfile}", "index.html", new StaticFileOptions
                { FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(labAssets) });
                endpoints.MapFallbackToFile("/agents", "index.html", new StaticFileOptions
                { FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(labAssets) });
            }
        });
        // Migration and synthetic import remain separate operator commands.
    }
}
