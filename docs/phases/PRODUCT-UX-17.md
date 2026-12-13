# PRODUCT-UX-17 — OFF-09 çevrimdışı politikalar kiracı (müşteri) ayarı, maker-checker

Durum: **AUTHORED + yerel hedefli testler geçti**. PG entegrasyon testleri yazıldı ama koşulmadı, **DEFERRED** (Docker yok). Bağımsız QA yapılmadı. Push yok.
Dal: `off09`, `da814bf1` tabanından açıldı. Commit'ler:
- `48d5f4a6` backend; migration `20261213140215_OfflinePolicySettings`
- `9d0b2979` UI

## Teslim edilenler
- **Kiracı ayarı:** `offline.PolicySettings` tablosu revizyonlu tutulur ve her müşteri için ayrıdır. 11 çevrimdışı modülün her biri şu alanları taşır:
  - açık/kapalı;
  - kira süresi (60 sn ile 86400 sn arası; sabit üst sınır yükseltilmedi);
  - kota;
  - alan sınıflandırma referansı.

  Kayıt sınırları:
  - En çok bir PROPOSED ve bir APPROVED kayıt bulunabilir (filtreli benzersiz indeks).
  - Satırlar silinmez: `audit.reject_mutation` tetikleyicisi bunu engeller.
  - Durum geçişlerini `Guard` korur.
  - `CK_OfflinePolicySetting_State` kısıtı "karar veren, öneren kişiden farklıdır" kuralını veritabanı düzeyinde de zorlar.
- **Maker-checker akışı:**
  1. Değişiklik gerekçeli bir öneri olarak girilir (`POST /api/v1/offline-policy-settings`).
  2. Öneriyi **başka bir kişi** onaylar ya da reddeder (`POST /{id}/decision`). Önerinin sahibi yalnız geri çekebilir.
  3. Kişi kendi önerisini onaylamaya ya da reddetmeye çalışırsa 403 `separation_of_duties` döner.

  Komut yolu `RiskCommands.Run` desenini izler: CSRF, `Idempotency-Key` makbuzu, SERIALIZABLE işlem, taze yetki kontrolü, denetimli SaveChanges ve `Version` eşzamanlılık belirteci. İçerik özeti uyuşmazsa 409 `version_conflict` döner.
- **Yetkiler:** `sync.policy.read`, `sync.policy.draft` ve `sync.policy.approve` yetkileri eklendi. Hiçbir role gömülmedi; müşteri rol tanımında atar (OFF-08 `sync.conflict.review` deseni).
- **Etkin politika:** operatör yapılandırmasıyla onaylı kiracı ayarından **en kısıtlayıcı olanı** uygulanır: modül kapalıysa kapalı, kira ve kota için en küçük değer.
  - Taslak, öneri, okunamayan satır ya da tenant uyuşmazlığı hiçbir şeyi açmaz (fail closed).
  - Onaylı bir ayar yoksa mevcut operatör davranışı aynen sürer.
  - Bu davranış `OfflineTenantPolicySource` ve `OfflineTenantPolicy` içindedir ve 11 uç dosyasına bağlandı. `WorkOrderOfflineEndpoints.cs` dosyasında yalnız tek satır değişti.
- **Parmak izi:** onaylı ayarın özeti, politikanın `TenantSetting` alanıyla parmak izine girer. Onaydan sonra eski kayıtla yapılan replay mevcut 403 `offline_policy_denied` ile reddedilir; renew de reddedilir.
  - Cihazdaki veri ve sunucudaki kayıt korunur; yeniden kayıt gerekir.
  - Ayar yokken alan `null` olur ve JSON'a yazılmaz. Böylece mevcut parmak izleri değişmez (testle kanıtlandı).
- **Anlık görüntü modülleri:** mürettebat sertifikası ve kontrollü doküman modülleri kiracı ayarıyla kapatılabilir ya da kısaltılabilir. Kapalıysa 403 `offline_policy_denied` döner.
- **Denetim:** her okuma ve komut güvenlik olayı olarak yazılır (`OfflinePolicySettingRead` ve `OfflinePolicySettingCommand`). Denetim izdüşümünde Revision, State ve ContentJson revizyon referansı olarak tutulur. Seed'de sahte onay yoktur.
- **Sözleşmeler:** uç profilleri, S1 kapsamı (sayaçlar +2), OpenAPI (957 yol, yalnız ekleme), `api.d.ts` ve rota anlık görüntüsü güncellendi.
- **UI:** `/app/offline-policy-settings` sayfası (Tanımlar ▸ Sistem):
  - EntityGrid modül tablosu;
  - bekleyen öneri paneli (gerekçe, Onayla/Reddet/Geri çek);
  - kendi önerisini onaylamaya karşı açık uyarı;
  - geçmiş listesi;
  - `/new` öneri formu (kira dakika olarak girilir, istemci tarafı doğrulama yapılır).

  Ayrıca 17 dil, TR/EN yardım (`reviewed: false`), menü, arama ve ayarlar gezintisi eklendi.

## Varsayımlar
- Onaylı ayar yoksa operatör yapılandırması geçerlidir. Kiracı ayarı yalnız kısıtlayabilir, operatör sınırını genişletemez.
- Her onay bütün modüllerin parmak izini değiştirir (özet tektir). Ayarı değişmemiş modüllerde de yeniden kayıt gerekir.
- Bir modül açıkken sınıflandırma referansı zorunludur. Her önerinin 11 modülün hepsini içermesi gerekir.

## Doğrulama (gerçek, `off09` dalı)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 hata / 0 uyarı |
| `dotnet tool run dotnet-ef migrations has-pending-model-changes` | "No changes have been made to the model since the last migration" |
| Domain `OfflinePolicySettingsPolicyTests` | 11/11 |
| Domain (tam) | 2726/2726 |
| API `OfflineTenantPolicyTests` | 15/15 |
| API EndpointProfileRegistry + S1AuditedWriteArchitecture + EndpointProfileSourceReview + EndpointProfileRegistryGuard + WorkspaceMenuLabel | 19/19 |
| API (Integration dışı, tam) | 793 test, 19 başarısız; hepsi `CopilotProviderTests` (aşağıda) |
| Persistence (Integration dışı, tam) | 335/335 |
| `py scripts/test_endpoint_profiles.py` | 6 OK |
| `py scripts/test_s1_audit_contract.py` | 1 OK |
| `py scripts/test_i18n_untranslated.py` | OK |
| `py scripts/test_regression_inventory.py` | 15 testten 1'i başarısız (aşağıda, taban `da814bf1`'de de var) |
| `npx tsc -b` | temiz |
| eslint (değişen dosyalar) | exit 0 |
| Vitest `OfflinePolicySettingsWorkspace.test.tsx` | 8/8 |
| Vitest ilgili 31 dosya (help, i18n, menu-v2, SettingsNav, App, route-registry, WorkspaceSearch, EnterpriseChrome…) | 1628/1628 |
| Vitest tam suite (`npx vitest run`) | 360 dosya, 5139 testten 27'si başarısız (12 dosya). Ayrıntılar aşağıda |
| Vitest başarısız dosyaların tek başına yeniden koşusu (12 dosya + `src/i18n`) | yalnız `TugOperationsWorkspace` testlerinden 1'i başarısız; diğerleri geçti |

### Vitest tam suite ayrıntısı
- **OFF-09 kaynaklı ve düzeltildi:** `code-label-backend` testi, yeni 409 `pending_change_exists` kodu için 17 dilde cümle istiyordu. Cümle `src/i18n/presentation/*.json` dosyalarına eklendi; yeniden koşuda test geçti.
- **Yük kaynaklı:** 15 test 5 sn, 1 test 20 sn zaman aşımına uğradı; ayrıca bunlara bağlı etiket bulunamadı hataları vardı. Dosyalar: DefectWorkspace, ShipOperations, WorkflowRuns, TugWorkspace, SignInPage, Workspace, CrewCatalog, RegulatoryRegister, UserAdmin, hardcoded-colors. Hepsi tek başına koşulduğunda geçti.
- **Tabanda var:** `TugOperationsWorkspace` testi "accepts the tug operations conflict source…" 8 kaynak listesi bekliyor. `sync-conflict-center-api.ts` ise tabanda `safetyEvent` dahil 9 kaynak istiyor, bu yüzden test 502 hatası veriyor. OFF-09 çakışma koduna dokunmadı.

### OFF-09 kaynaklı olmayan başarısızlıklar
- **`CopilotProviderTests` (19):** Anthropic SDK içinde "header 'Authorization' does not support multiple values" hatası. OFF-09 Copilot koduna ve paket sürümlerine dokunmadı. Bu yüzden hata ortamdan kaynaklanıyor olabilir; Claude Code alt oturumunda çalışmak bir etken olabilir. PRODUCT-UX-14'te bu testler geçiyordu. Taban commit'te yeniden koşulmadı.
- **`test_regression_inventory`:** `api_path_removed /api/v1/invitations/accept`. Bu yol rota anlık görüntüsünde var, ama taban `da814bf1`'in OpenAPI'sinde de yok (yol LocalIdentity tarafına taşındı). Bu görev kapsamında LocalIdentity'ye dokunulmadı; kimlik dalının sahibi düzeltmeli.

## DEFERRED
- PG entegrasyonu: `OfflinePolicySettingApiTests` (3 test). Kapsamı:
  - onay sonrası eski kayıtla replay/renew → 403, cihaz verisi korunuyor;
  - kendi önerisini onaylama → 403;
  - ikinci öneri → 409;
  - kapalı modülde kayıt → 403;
  - yabancı kiracı → 404;
  - yetkisiz kullanıcı → 403.

  Testler yazıldı, koşulmadı.
- Bağımsız QA ve CI.
- İstemci: anlık görüntü uçlarındaki yeni 403 durumunun cihaz ekranlarında modül kapalı olarak açık biçimde gösterilmesi. Şu an genel politika reddi metni kullanılıyor.

## Açık kararlar
- Özet modül başına mı, tek mi olmalı? Şu an tek: her onay bütün kayıtları yeniler.
- Kira üst sınırı 24 saatte tutuldu. 36–72 saatlik seyirler için yükseltme kararı insan/operasyon kararıdır.
- Denetim geçmişi ekranında yeni varlık türü (`OfflinePolicySetting`) için filtre ve etiket kaydı yapılmadı.
