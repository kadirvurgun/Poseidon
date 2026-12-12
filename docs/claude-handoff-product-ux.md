# Claude handoff — ürünleşme (product-ux)

STATUS: IN_PROGRESS
Güncelleme: 2026-12-11 09:50 (etkileşimli oturum)
in_progress: (yok)

## Görev
Kullanıcı 11.12.2026: uygulamayı profesyonel satılabilir hale getir. Menü İşlemler/Raporlar/Tanımlamalar/Altyapı; her işlem sayfası önce grid (filtre, sırala, sayfala, Yeni/Görüntüle/Düzenle/Sil); müşteri kendi ana verisini (gemi vb.) tanımlayabilsin. 5 saatlik zamanlanmış oturumlarla devam.
- Analiz ve paket listesi: `docs/analysis/product-ux-gap-20261211.md` (bölüm 3 = iş sırası).
- PO aday geliştirmeleri: `docs/requirements/po-rad-20261210.md` (UX/MD paketlerinden sonra RAD-001/002/004/015).

## Dal ve kurallar
- Dal: `feature/product-ux-20261211`, worktree `.runtime/worktrees/product-ux`, taban `feature/local-identity-20261209` @ 3c9d22b1.
- Kimlik (Keycloak kaldırma) kullanıcının **başka oturumunda** `feature/local-identity-20261209` (PR #72) dalında sürüyor. O dala ve `.runtime/worktrees/local-identity` worktree'sine **dokunma**. O dal ilerlerse buraya `git merge origin/feature/local-identity-20261209` ile al (rebase yok). Kimlik/oturum dosyalarını (`backend/Poseidon.Api/LocalIdentity*`, `frontend/src/identity/*`) değiştirme.
- PR: büyük paket mantığı. Bu dal push edilir (CI koşar); PR, PR #72 birleştikten sonra main'e tek bundle PR olarak açılır.
- Test: paket sonunda hedefli testleri gerçekten koş (vitest ilgili dosyalar, dotnet hedefli sınıf). Docker yanıtsızsa PG testleri DEFERRED. PASS uydurma.
- Kota: `usage.json` `fiveHourPct` ≥95 → dur, bu dosyayı güncelle, commit/push. ≥90 → yeni alt-ajan yok. En fazla 3 alt-ajan.

## Sıradaki iş (sıra)
1. **CI / push DURDU (protokol 5. madde):** bu dalda art arda 4 kırmızı/iptal koşu var (son: 48724479896 @ 53b9c7af). Kırmızının tamamı taban daldan miras: API `A_tenant_role_is_published_by_another_person_and_changes_only_its_assigned_member` (TenantRoleGovernanceTests.cs:54/125/188), `Registered_command_and_read_profiles_are_enforced_by_the_actual_host` (EndpointProfileRegistryTests.cs:206-207), `Sessions_are_revocable_and_an_impersonated_session_is_read_only_and_audited` (LocalIdentityApiTests.cs:265/304) ve gizli tarama 222/201 bulgu — aynı hatalar `feature/local-identity-20261209` koşusunda da var. Bu dala ait tek hata (manual rol eşlemesi) 53b9c7af ile düzeldi; VesselRegistryTests CI'da geçti (752/755). Yerel commit'ler 6fe8908c..95758b43 PUSH EDİLMEDİ. Devam koşulu: kimlik oturumu d70cef84 ile düzeltme attı; onun CI'ı yeşil/bu 3 test geçerse `git merge origin/feature/local-identity-20261209` (rebase yok) yap, hedefli testleri koş, sonra TEK push. Kimlik dalı hâlâ aynı testlerde kırmızıysa push etme, kullanıcıya rapor et.
2. **MD-01/02 kalanları**: bağımsız QA (yazar ≠ inceleyici) MD-01+MD-02 backend+UI; pasif gemi seed'i; gemi seçici/araç değiştiricide pasif gemiler; RAD-006 kimlik geçmişi; MD-02 400 alan kodları (`invalid_code`, `kind_mismatch`, `unknown_reference`, `retired`) için ayrı UI metni (şu an genel "bilgileri kontrol edin").
3. **MD-03 kalan:** eğitim tipleri (HR eğitim planı kataloğu), Şirketler sayfasını (`ProductApp` companies sekmesi) EntityWorkspace'e taşı + şirket pasife alma.
4. MD-04 → OP-01…06 (işlem sayfalarını grid-first) → RPT-01 → SET-01 → RAD paketleri.

## UAT notu
`esra` UAT sunucusunda açılmış gerçek PO hesabı, kodda seed yok. Yeni gemi eklemek için hesabın `directory.write` + kiracı geneli yönetim yetkisi olan bir rolde olması gerekir (Ayarlar › Kullanıcılar ve yetkiler). Dağıtımdan sonra kontrol et.

## Yapılanlar
- 12.12 **MD-03 (kısmi)**: Limanlar, Tedarikçiler, İş izni iş türleri, Zorunlu sertifikalar Tanımlamalar altında ayrı grid sayfaları (`CompanyListWorkspace`, `/app/ports|suppliers|ptw-work-types|required-certificates`). Yeni tablo yok: mevcut sürümlü şirket kuralı listeleri (PORT_LIST, SUPPLIER_LIST, PTW_WORK_TYPES, REQUIRED_CERTIFICATES) kullanılır; Yeni/Düzenle sürüm bölümünü açar, Sil kaydı taslak sürümden çıkarır, başka kişi onaylar. Menü görünürlüğü config.read (company-rules ile aynı). 17 dil, TR/EN yardım. Yerel: tsc 0, eslint temiz, vitest yeni 6/6 + kurallar 10/10 + yardım/menü/ayarlar 1082/1082 + i18n/chrome 95/95, manual 14/14, backend Release build 0/0, WorkspaceMenuLabel+EndpointProfileRegistry 5/5. Kimlik dalı c550fdb9 CI hâlâ kırmızı → push yok.
- 11.12 ~09:45 **MD-02** backend (alt-ajan 6d54054f, merge 37bc1b83): FleetGroup + VesselType tabloları, migration `20261211061647_FleetGroupsAndVesselTypes`, `/api/v1/fleet-groups`, `/api/v1/vessel-types` (CRUD + status + kullanılmıyorsa DELETE, aksi 409 resource_in_use), `POST /api/v1/vessels/{id}/classification`, registry satırına fleetGroup/vesselType + filtre, demo fixture. Yerel: build 0/0, Domain 2464/2464, Persistence unit 313/313, API profile/label 8/8, has-pending-model-changes yok; PG DEFERRED. UI (95758b43): Tanımlamalar › Filo grupları / Gemi tipleri (`ClassificationWorkspace`), gemi listesinde grup/tip sütun+filtre, gemi kaydında sınıflandırma atama, 17 dil, TR/EN yardım; vitest ilgili 21/21 + menü/yardım/ayarlar/kod 1073/1073; backend WorkspaceMenuLabel+EndpointProfileRegistry 5/5.
- 11.12 ~08:30 **UX-03** (7da2a6c7): Şirketler ve Kod listeleri Tanımlamalar altında ayrı sayfa (sekme değil); Ayarlar bölümü → Altyapı; Ayarlar hub'ında Tanımlamalar kategorisi; PO menü dışa aktarım testi UX-03 sapmalarını açıkça listeler.
- 11.12 ~07:30 **UX-02** (6fe8908c): `EntityWorkspace` kabuğu (rota kuralı `entity-route.ts`, sayfa içi geçiş, kirli form koruması, sunucu liste/kayıt yükleyici, idempotency anahtarı); gemi sayfası kabuğa taşındı.
- 11.12 ~06:00 CI düzeltmesi 53b9c7af (yardım rolleri).
- 11.12 ~02:00 **MD-01 Gemiler ve römorkörler** (commit a8835746 backend, ce91e366/0f4ea70d/74648c9e/fceb55c0 UI): `Vessel.Status/StatusChangedAt/StatusReason` + migration `20261210213711_VesselRegistryStatus`; `GET /api/v1/vessel-registry` (+`/{id}`), `POST /api/v1/vessels/{id}/status`; yeni menü bölümü Tanımlamalar › Gemiler ve römorkörler (`/app/vessel-registry`), EntityGrid listesi, kayıt görünümü, pasife alma/aktifleştirme, TR/EN yardım. Yerel: Release build 0 uyarı; Domain 2457/2457; Persistence unit 310/310; EndpointProfileRegistry 4/4; WorkspaceMenuLabelTests 1/1; script test_s1_audit_contract + test_endpoint_profiles OK; vitest product+components+i18n+help 4635/4635. Tam vitest: 9 hata yalnız `scripts/offline-shell-build.test.ts` (bilinen Node 22 yerel ortam farkı, CI Node 26; ürün kusuru değil). PG entegrasyon DEFERRED (Docker yanıtsız).
- 11.12 ~01:00 **UX-01 EntityGrid** (ce4c7ea5): sıralama/sütun filtresi/sayfalama/seçim/komut çubuğu/onay/çift tık/CSV/URL durumu, 17 dil; pattern testleri 37/37.
- 11.12 00:30: analiz + RAD belgesi yazıldı, PO belgesi `docs/requirements/sources/` altına kopyalandı. Kod değişikliği yok.
