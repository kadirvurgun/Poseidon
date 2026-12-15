# PRODUCT-UX-16 — OFF-07 bakım kaydı yerelde tamamlandı, bağlantıda gönderildi (RAD-001-AC5)

Durum: **AUTHORED + yerel hedefli testler geçti**. PG entegrasyon testleri yazıldı ama koşulmadı, **DEFERRED** (Docker yok). Bağımsız QA yapılmadı. Push yok.
Kaynak: `docs/requirements/po-rad-20261210.md` RAD-001-AC5; plan `docs/analysis/rad-001-002-gap-20261213.md` OFF-07, §5, §6, §7.5.
Dal: `off07` (taban `feature/product-ux-20261211` da814bf1). Commit'ler: 0a5f96ec (backend, migration `20261213135828_WorkOrderCompletionRequest`), b3cabf1c (UI).

## Teslim edilenler
- **Yeni çevrimdışı işlem:** mevcut iş emri kanıt dikeyine `work-order.completion-request.v1` eklendi. Cihazdaki "yerelde tamamlandı" beyanı replay'de yalnız bir **tamamlanma talebi** olarak kaydedilir:
  - tablo `offline.WorkOrderCompletionRequests`,
  - durum yalnız `PENDING_REVIEW`, köken `OfflineCapturedUnverified`,
  - kayıt değiştirilemez ve silinemez (SaveChanges koruması + tetikleyici + CHECK).
- **İş emri durumu değişmez:** replay yürütme başlığına (head) hiç yazmaz. Completed, Verified veya Effective üretilmez. Bunu bir değişmezlik denetimi (`offline_replay_invariant`) ve veritabanı CHECK'leri güvenceye alır:
  - `Committed` sonucu yalnız kanıt işlemine aittir,
  - `CompletionRequested` sonucu yalnız tamamlanma işlemine aittir,
  - talep yalnız `IN_PROGRESS` iken kaydedilir.
- **Sunucuda yeniden denetlenenler:** kimlik, kiracı, gemi, `workorder.execute` yetkisi, insan aktör (AI/servis → 403 `human_authority_required`), politika parmak izi, yetki özeti ve OFF-01 kira penceresi (409 `offline_capture_outside_lease`).
  - Aynı komut kimliği farklı içerikle gelirse 409 `offline_command_reused` döner.
  - Talep, o anki çevrimiçi SUBMIT kurallarına göre yeniden değerlendirilir. Sonuç kapalı bir kod olarak saklanır: `NO_EVIDENCE_RECORDED`, `REQUIRED_EVIDENCE_MISSING`, `REQUIRED_EVIDENCE_POLICY_UNCONFIGURED`, `EVIDENCE_PRESENT_PENDING_HUMAN_REVIEW`. Hiçbiri "hazır" veya "tamamlandı" anlamına gelmez.
- **Zincir:** tamamlanma beyanı, cihazın kendi son (reddedilmemiş) kanıt yakalamasını `predecessorCommandId` ile bildirir.
  - Sunucu, o yakalamanın bıraktığı sürümü taban sayar. Böylece cihazın kendi kanıtı kendi tamamlamasını çakışmaya düşürmez.
  - Öncül henüz kaydedilmemişse 409 `offline_predecessor_pending` döner.
- **Çakışma:** başka bir sunucu değişikliği olduysa ya da yürütme artık `IN_PROGRESS` değilse (gönderilmiş, doğrulanmış, kapatılmış, iade edilmiş) sonuç `MaterialConflict` olur.
  - Çakışma, çakışma merkezinde `workOrderEvidence` kaynağı altında görünür (OFF-08 gözden geçirici listesi dahil). Değer gösterilmez.
  - Çözüm yalnız açık insan seçimiyle yapılır:
    - "sunucuyu tut": `ServerRetained`, talep oluşmaz;
    - "güncel kayıt üzerinden yeniden talep et": yalnız `IN_PROGRESS` iken mümkündür.
- **Politika açılımı:** `WorkOrderOfflinePolicy.AllowCompletionRequest` varsayılan olarak kapalıdır.
  - Kapalıyken parmak izine girmez; mevcut enrollment'lar etkilenmez.
  - Açılınca parmak izi değişir ve yeniden enrollment gerekir.
- **Bekleyen talep listesi:** `GET /api/v1/work-order-offline/{wo}/completion-requests?vesselId=` ucu eklendi.
  - İş emri okuma hakkı olan herkes görür. Başka gemi veya bilinmeyen iş emri 404, okuma hakkı yoksa 403 döner. Okuma denetim izine yazılır.
  - Liste değer içermez: talep edenin kimliği yok (yalnız `requestedByMe`), kanıt değeri yok.
  - `executionChangedSince` alanı, çevrimiçi SUBMIT/VERIFY/CLOSE yolunun talepten sonra ilerleyip ilerlemediğini gösterir.
- **UI:**
  - İş emri çevrimdışı panelinde "Tamamlandı olarak işaretle (senkron bekliyor)" düğmesi var.
  - Etiketler: önce "Tamamlandı – senkron bekliyor" (uyarı tonu), replay'den sonra "Tamamlama talep edildi – inceleme bekliyor" (bilgi tonu). Hiçbir zaman yeşil, hiçbir zaman "doğrulandı".
  - Beyan, gönderilmeden önce şifreli IndexedDB kuyruğuna yazılır. Sayfa yenilense de kuyrukta kalır.
  - Senkronda önce kanıtlar, sonra tamamlanma beyanları gönderilir.
  - Reddedilen beyan cihazda terminal olarak kalır.
  - Yürütme panelinde "İnceleme bekleyen tamamlama talepleri" listesi var; listede "talep, tamamlama değildir" notu yer alır.
- **Ekler:** komuta panosu makbuz kodu `COMPLETION_REQUESTED_PENDING_REVIEW`; `sync/operations` ve çakışma merkezi istemcileri `CompletionRequested` sonucunu kabul eder; metinler 17 dilde.

## Kararlar ve varsayımlar
- **D-STATE-01 açık:** yeni durum sözlüğü icat edilmedi. Talebin tek durumu `PENDING_REVIEW`. Talep bir sonraki adımda yalnız mevcut çevrimiçi yoldan işlenir: `SUBMIT`, yani "kanıtı gönder" (`workorder.execute`), sonra `VERIFY` ve `CLOSE` (bağımsız insan). Talep kaydı kapanmaz, onaylanmaz; liste güncel yürütme durumunu yanında gösterir.
- **Değişmez kayıt:** talep kaydı hiç değişmediği için eşzamanlılık belirteci taşımaz. Değişebilir aggregate olan yürütme başlığında zaten `xmin` satır sürümü var ve replay ona yazmaz. Eşzamanlı çevrimiçi SUBMIT, SERIALIZABLE işlem içinde 409 `offline_retry` verir.
- **İnsan beyanı:** tamamlanma beyanı bir kişinin beyanıdır. Bu yüzden çevrimiçi SUBMIT'ten daha sıkı tutuldu ve yalnız insan aktöre izin verildi.
- **Çakışma merkezi satırı:** satır `resourceKind=null` ile kanıt satırıyla aynı kaynakta görünür. İşlem türü yalnız korumalı detayda (`operation`, `currentState`) yer alır.

## Doğrulama (dal `off07`, b3cabf1c; gerçek komutlar)
Repo içi SDK: `DOTNET_ROOT=<repo>/.tools/dotnet`.

| Kontrol | Komut | Sonuç |
|---|---|---|
| Build | `dotnet build Poseidon.slnx -c Release` | 0 hata / 0 uyarı |
| Migration farkı | `dotnet-ef migrations has-pending-model-changes --context PoseidonDbContext --project backend/Poseidon.Persistence --startup-project backend/Poseidon.DbMigrator --configuration Release --no-build` | "No changes have been made to the model since the last migration." |
| Domain | `dotnet test --project tests/Poseidon.Domain.Tests ... --filter-class Poseidon.Domain.Tests.WorkOrderCompletionRequestRulesTests --filter-class ...WorkOrderExecutionPolicyTests` | 11/11 |
| API (Integration dışı, tam) | `dotnet test --project tests/Poseidon.Api.Tests ... --filter-not-trait Category=Integration` | 780/780; EndpointProfileRegistry ve yeni `WorkOrderCompletionRequestPolicyTests` dahil |
| Persistence Unit | `dotnet test --project tests/Poseidon.Persistence.Tests ... --filter-trait Category=Unit` | 218/218; yeni `WorkOrderCompletionRequestStorageGuardTests` dahil |
| Persistence denetim kodu + migration sırası | `--filter-class ...ApiSecurityAuditLiteralCodeTests --filter-class ...MigrationIdOrderingTests` | 12/12 |
| Endpoint profilleri | `py scripts/test_endpoint_profiles.py` | 6 OK |
| S1 denetim sözleşmesi | `py scripts/test_s1_audit_contract.py` | 1 OK |
| OpenAPI | `py scripts/export_openapi.py` | 956 yol; `npm run generate:api` ile `api.d.ts` yeniden üretildi |
| Regresyon envanteri | `py scripts/test_regression_inventory.py` | 14/15. Tek hata `api_path_removed /api/v1/invitations/accept`; bu taban da814bf1'de de var (o sürümün OpenAPI'sinde bu yol yok, kimlik dalı konusu), OFF-07 ile ilgisi yok |
| TypeScript | `npx tsc -b --pretty false` | 0 |
| ESLint (değişen dosyalar) | `npx eslint --max-warnings 0 <7 dosya>` | 0 |
| i18n | `py scripts/i18n_untranslated.py` | 17 dilde missingKeys 0, extraKeys 0 |
| Vitest (OFF-07 + ilgili) | `npx vitest run work-order-completion-offline, WorkOrderExecutionPanel, work-order-execution-api, offline-refusal, sync-operations, sync-conflict-center-api, ConflictCenterWorkspace, offline-chaos, CommandDashboardWorkspace, pilot-offline-journey` | 106/106 (10 dosya) |
| Vitest i18n | `src/i18n` (aynı koşuda) | geçti |
| Vitest `WorkOrderWorkspace.test.tsx` | tek başına | 11/11. Paralel 14 dosyalık koşuda 5 test 5 sn zaman aşımına düştü (makine yükü); tek başına temiz |

## DEFERRED / yapılmayanlar
- **PG entegrasyon testleri** (`tests/Poseidon.Api.Tests/WorkOrderCompletionRequestApiTests.cs`, 3 test) yazıldı, koşulmadı. Kapsadıkları:
  - talep kaydı, idempotens ve `offline_command_reused`,
  - `sync/operations` makbuzu, değersiz liste, sonrasında çevrimiçi SUBMIT,
  - çakışma, çakışma merkezi ve yalnız keepServer seçeneği,
  - öncül bekliyor, AI aktör, politika kapalı, kira dışı,
  - başka gemi 404, okuma hakkı yok 403.
- Tam vitest koşusu, tam `eslint .`, Playwright ve bağımsız QA yapılmadı.
- Graphify güncellemesi yapılmadı (bu worktree'de `graphify-out/` yok).

## Açık kararlar
- **D-STATE-01:** iş emri tamamlanma durum sözlüğü. Talebin "kabul / ret" gibi bir sonuca bağlanıp bağlanmayacağı ve kim tarafından bağlanacağı açık.
- **Politika açılımı:** `AllowCompletionRequest` bugün operatör yapılandırması. Müşteri ayarına taşınması OFF-09'a aittir.
- **Çakışma merkezi işlem türü:** çakışma merkezinde tamamlanma çakışmasının ayrı bir `resourceKind` ile gösterilmesi gerekiyor mu? Bu bir sözleşme değişikliğidir; OFF-08 ile birlikte değerlendirilmeli.

## QA düzeltmeleri (13.12.2026, bağımsız QA bulguları)
Taban: `45d32269`. Bulgu 3 (çakışma merkezinde `Kind`) diğer ajanın işi; burada ele alınmadı.

| # | Bulgu | Düzeltme |
|---|---|---|
| 1 MAJOR | Öncül kanıt (E1) cihazda kesin reddedilirse (`offline_capture_outside_lease`, sunucuda sonuç yok) tamamlama beyanı C sonsuza kadar `409 offline_predecessor_pending` alıyordu. UI "bekliyor" durumunda takılı kalıyor, `canMarkCompleted` false dönüyordu ve beyan silinemiyordu. | **İstemci:** `replay()` ağa gitmeden önce adı geçen öncülü yerel kuyrukta arar. Öncül reddedilmiş, `offline_predecessor_unavailable` işaretli ya da silinmişse C, OFF-05/06 ile aynı kodla (`offline_predecessor_unavailable`) kesin olarak işaretlenir (zarf alanı `rejected`) ve bir daha gönderilmez. Uzlaştırmaya da katılmaz. Görünüm `stale` olur, etiketi "Gönderilmedi: dayandığı önceki kanıt artık mevcut değil" ve tonu `danger`dır. Satır `OfflineRefusedRecords` listesinde yer alır; onay kutusu işaretlenmeden "Cihazdan sil" düğmesi etkin olmaz. Yeni bir beyan verilebilir; yeni beyan reddedilen kanıtı öncül olarak göstermez. Öncül yalnızca henüz kaydedilmemişse beyan beklemeye devam eder. **Sunucu:** değişmedi. Reddedilen bir kayıt için sunucuda sonuç satırı yazılmaz, bu yüzden sunucu reddi bilemez. Karar cihazda verilir. |
| 2 MINOR | `ChainBase`: öncül E1 MaterialConflict iken `keepServer` (ServerRetained) ile çözülmüşse C yanlışlıkla `CompletionRequested` olabiliyordu. | Bu durumda `ChainBase` artık null döner, dolayısıyla C `MaterialConflict` olur. `useCaptured` (Committed) çözümünde taban, çözümün bıraktığı sürüm olmaya devam eder. Cihazın kendi `keepServer` çözüm kaydı doğrudan öncül gösterilirse taban, insanın gördüğü sunucu sürümüdür. Domain testi güncellendi. |
| 4 | Politika açma/kapama ile parmak izi davranışı belgelenmemişti. | **Davranış:** `AllowCompletionRequest` yalnız açıkken parmak izine girer. Açmak, kapalıyken yapılmış tüm kayıtları geçersiz kılar. Kapatmak, açıkken yapılmış kayıtları geçersiz kılar ve açılmadan önceki kayıtları yeniden geçerli yapar. Bu eski kayıtlar tamamlama işlemini hiç taşımadığı için yalnız kanıt gönderebilir. Kayıt üzerindeki `AllowCompletionRequest` kontrolü derinlemesine savunmadır; parmak izi kontrolü önce çalıştığı için normal akışta ulaşılmaz. **Test:** birim testi `Toggling_the_opt_in_moves_the_fingerprint_and_switching_it_off_restores_the_pre_enable_fingerprint` eklendi. API testinde politika kapatılınca bir kanıt gönderimi de `offline_policy_denied` alır. Kanıt opt-in ile sınırlanmadığı için bu, reddin parmak izi dalından geldiğini ayırt eder. |
| 5 | `Down` migration'ı, `CompletionRequested` satırları varken CHECK kısıtını geri yükleyip başarısız olabiliyor ya da soy kaydını silebiliyordu. | **Seçim:** yalnız ileri yönlü migration. `Down`, açık mesajla `NotSupportedException` fırlatır; `OfflineApplication` ve `RegulatoryQualification` migration'larıyla aynı politikadır. `MigrationRollbackTests` bu istisnayı tolere eder (geçti). |
| 6 | `requested` durumundan sonra iş emri IN_PROGRESS'e döndüğünde yeni beyan verilemiyordu. | **Sunucu:** ikinci talebe zaten izin veriyor (enrollment başına benzersizlik yok). Yeni beyan önce `MaterialConflict` olur; insan açıkça `useCaptured` ("mevcut kayda karşı talep et") seçerse ikinci bir `CompletionRequested` kaydı oluşur. **İstemci:** `canMarkCompleted(rows, {state, revision})`. Kaydedilmiş bir talep, çevrimiçi yürütme IN_PROGRESS durumunda ve talep revizyonundan daha yeni bir revizyondaysa engel olmaktan çıkar. Panel `revision` bilgisini `WorkOrderExecutionPanel`'den alır. Çevrimdışıyken yürütme bilinmediği için talep engellemeye devam eder. |
| 7 | Talep listesinde yükleme durumu ve `hasMore` göstergesi yoktu. | Yükleme sırasında "Tamamlama talepleri yükleniyor…" gösterilir (`data-state="loading"`). `hasMore` için "Daha fazla talep var; ilk 25 talep gösteriliyor." gösterilir. |
| 8 | Liste uç noktası, canlı aktör yeniden kontrolünden önce "Success" denetim kaydı yazıyordu. | Başarı denetimi canlı aktör kontrolünden sonraya taşındı. |
| 9 | Eksik testler | Aşağıda listelendi. |

Yeni i18n anahtarları (17 dil, gerçek çeviri): `completionStale`, `completionPredecessorUnavailable`, `requestsLoading`, `requestsMore`.

### Eklenen testler
- **Domain:** `ChainBase` keepServer → null → `MaterialConflict`; doğrudan `ServerRetained` öncül tabanı.
- **API birim:** parmak izi aç/kapa testi.
- **PG entegrasyon (yazıldı, DEFERRED):**
  - `Completion_list_and_replay_never_cross_the_tenant_boundary`: yabancı kiracı gemisinde liste 404 döner. Replay tek tip kapı reddi olan `403 permission_denied` alır; bu, hak yokluğuyla aynı kod olduğu için varlık bilgisi sızdırmaz. Bilinmeyen kayıt 404 döner. Hiçbir satır yazılmaz.
  - `Completion_chained_on_an_unresolved_or_server_retained_evidence_conflict_is_a_material_conflict`.
  - `After_a_return_to_in_progress_a_new_completion_resolved_with_use_captured_is_a_second_pending_request`: `useCaptured` ⇒ `CompletionRequested`, ikinci talep ve iade sonrası akışı kapsar.
  - Mevcut politika testine kanıt ret satırı eklendi.
- **Vitest:**
  - öncül bekliyor (panel "bekleniyor" ve "pending sync" gösterir),
  - öncül reddedildi veya silindi: `stale`, ağa çıkmaz, yeniden yükleme sonrası korunur, onaysız silinemez, onayla silinir, yeni beyan öncülsüz olur,
  - panelde takılı durum ve onaylı silme,
  - iade sonrası yeniden beyan kuralı,
  - liste yükleme durumu ve `hasMore`,
  - `sync-conflict-center-api` `CompletionRequested` çözümünü yalnız `workOrderEvidence` için kabul eder,
  - `sync-operations` `CompletionRequested` makbuzunu yalnız `WorkOrderEvidence` alanında kabul eder.

### Gerçek sonuçlar (yerel, `.tools/dotnet`)
| Kontrol | Komut | Sonuç |
|---|---|---|
| Release build | `dotnet build -c Release` (Poseidon.slnx) | 0 uyarı, 0 hata |
| Domain | `dotnet test --project tests/Poseidon.Domain.Tests -c Release --no-build --filter-class '*WorkOrder*'` | 56/56 |
| API (Integration dışı) | `... Poseidon.Api.Tests ... --filter-class '*WorkOrderCompletionRequestPolicyTests' --filter-class '*EndpointProfileRegistryTests'` | 7/7 |
| Persistence | `... Poseidon.Persistence.Tests ... --filter-class '*WorkOrderCompletionRequestStorageGuardTests' --filter-class '*MigrationRollbackTests' --filter-class '*MigrationIdOrderingTests'` | 18/18 |
| Migration farkı | `dotnet ef migrations has-pending-model-changes ... --configuration Release --no-build` | "No changes have been made to the model since the last migration." |
| Endpoint profilleri | `py scripts/test_endpoint_profiles.py` | 6 OK |
| S1 denetim | `py scripts/test_s1_audit_contract.py` | 1 OK |
| TypeScript | `npx tsc -b` | çıkış 0 |
| ESLint | `npx eslint <değişen 6 dosya>` | çıkış 0 |
| i18n | `py scripts/i18n_untranslated.py` | 15 çeviri dili + en/en-GB (17 dil); missingKeys 0, extraKeys 0 |
| Vitest | `npx vitest run work-order-completion-offline, sync-conflict-center-api, sync-operations` | 40/40 |
| Vitest (ilgili) | `npx vitest run offline-refusal, pilot-offline-journey, work-order-execution-api, WorkOrderExecutionPanel` | 26/26 |

### DEFERRED
- PG entegrasyon testleri koşulmadı. `WorkOrderCompletionRequestApiTests` artık 6 test içeriyor; Docker kullanılmadı.
- Tam vitest ve Playwright koşulmadı. Bağımsız QA tekrar yapılmadı.
- `graphify update` yapılmadı.
