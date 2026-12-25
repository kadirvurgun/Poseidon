# FINAL-CLEANUP-20261223 — Bildirim yükseltme kurallarının motora bağlanması, yardım başlığı, eski kod kataloğu çevirileri

Durum: AUTHORED_LOCALLY_VERIFIED_NOT_ACCEPTED (yerelde doğrulanmış alt paket; canonical sprint veya sürüm kapısı değildir). CI ve PR/merge koordinatörde.
Dal: `feature/final-cleanup-20261223` (taban `origin/feature/uxf-10-forms-20261223` @ ee4c4582).
Kaynak: koordinatör görevi 23.12.2026 (kullanıcı: "son sohbetlerdeki yarım işleri tamamla"), `docs/phases/UXF-10.md` "Sınır" maddesi (motor kuralları okumuyordu),
13.05 #16 "Bildirim ve Eskalasyon Motoru", 58.01 PL-035/PL-036; PO geri bildirimi (yardım başlığı "Mobil görevlerim", Almanca "Review required").

## 1. Bildirim yükseltme kuralları motora bağlandı
- `NotificationEngine` (yenile komutu ve `NotificationScheduler`) yürürlükteki kiracı kurallarını (`NotificationEscalationRule`) aynı SERIALIZABLE iş işleminde,
  normal kiracı filtresiyle okur. Yalnız bakım bildirimi aileleri: `MAINTENANCE_DUE`, `MAINTENANCE_REVIEW_REQUIRED`, `ANY`
  (`NotificationEscalationRulePolicy.EngineSourceKinds`). Sertifika/tatbikat/eğitim/MoC (DueNoticeEngine) kuralları şimdilik tanımdır; sayfa bunu yazar.
  **Not 24.12.2026:** bu aileler de artık motora bağlı (REST-BACKEND-20261224, `DueNoticeEngine.CompanyRulesAsync`); sayfadaki "yalnız tanım" notu kaldırıldı.
- Karar (`NotificationEscalationRulePolicy.Decide`): yalnız **Açık** (alındı onayı verilmemiş) ve işletmeci yükseltme yolu **olmayan** bildirim
  (`Notifications:Rules` EscalateAt/EscalationRoleId önceliklidir); kapsayan, aktif, bekleme süresi dolmuş kurallar içinde en kısa bekleme, sonra ad, sonra id.
- Hedef kullanılabilirliği: ROL = sabit sistem paketi veya yayımlanmış, emekli olmayan işletmeci rolü **ve** bu gemide bildirim okuma izinleri olan
  (directory/notification/maintenance/equipment.read) servis dışı bir kişide tutuluyor; KİŞİ = aktif üyelik **ve** o kişi bu gemide okuyabiliyor
  (`NotificationEndpoints.Readers`). Kullanılamayan hedef sessizce yükseltilmez/atlanmaz: bir sonraki uygun kurala geçilir; hiçbiri yoksa bildirim **Açık**
  kalır, `EscalationIssue=TargetUnavailable` + `EscalationBlocked` olayı bir kez yazılır; kural yürürlükten çıkınca `EscalationCleared` ile geri alınır;
  bildirim onaylanınca/kaynak değişince sorun aynı güncellemede temizlenir.
- İdempotent: yalnız Açık bildirim bir kez Yükseltildi olur; değişmeyen sorun hiçbir şey yazmaz; olay sırası revizyona bağlı (benzersiz indeks).
- KİŞİ hedefi bildirimi kendi üyeliğiyle (`AccountMembershipIds.For`) Yükseltildi olayından sonra görür ve onaylayabilir; yönetici olmayan başka kimse görmez.
- Kalıcılık: migration `20261223190452_FinalCleanupEscalationEngine` (`EscalationRuleId`, `EscalationMembershipId`, `EscalationIssue`,
  `CK_Notification_Escalation`, `IX_Notification_EscalationMembership`, `engagement.guard_notification` yalnız kiracı kuralı geçişlerine izin verecek şekilde
  yenilendi; Down eski fonksiyonu geri yükler). EF koruması (`PoseidonDbContext.NotificationEscalationChangeAllowed`) aynı kuralı uygular.
- Denetim: Notification satırı için State, EscalationTarget (ROLE/PERSON, id yok) ve EscalationIssue önce/sonra; kural adı/kişi id'si yazılmaz.
- API: `NotificationDto` + `escalationRuleId`, `escalationTarget`, `escalationIssue`; kural uçlarında `engineReadsRules=true` ve açıklamalar; yeni yazma ucu yok
  (S1/endpoint-profile/critical_write sayıları değişmedi). OpenAPI ve `generate:api` güncel.
- Ön yüz: bildirim panelinde "rol/kişiye kural ile yükseltildi" ve "yükseltme hedefi kullanılamıyor" uyarısı, grid'de rozet; kural sayfası notu; bildirim
  yardım sayfası (16 dil dosyası) yeni durumu anlatır. 17 dil.
- Bilinçli karar: motor bildirimi her zaman yapılandırılmış Info/Warning/Critical önem taşır (`NotificationPolicy.Valid`); "Unknown" yalnız motorun hiç
  değerlendirmediği SyntheticUnverified fikstür satırlarında vardır.

## 2. Yardım başlığı
- `mobile-task-center` "Gelen kutum" sayfasının açılış görünümü; sayfa başlığı, sekme başlığı, yardım paneli ve yardım rehberi artık menü etiketi
  (`pairs.m_a2e0002000000002`) ile aynı. Menü etiketi 14 dile çevrildi; 14 dile rehber eklendi. Test: `src/help/help-page-title.test.ts`.

## 3. Eski kod kataloğu
- `frontend/src/i18n/presentation/<dil>.json` `codes` (623 anahtar, `codeText()`): EN ile aynı kalan 115 anahtar bulundu; 14 dilde 98'er anahtar
  (1.372 metin) çevrildi (ör. de `REVIEW_REQUIRED` = "Prüfung erforderlich"). İzin listesi (birim/kısaltma ve dilde gerçekten aynı sözcükler) testte yorumlu.
  Test: `src/lib/code-label-translations.test.ts` (EN'e eşit yeni değer veya bayatlamış izin girdisi testi kırar).

## Bağımsız QA ve düzeltmeler
Karar ACCEPT_WITH_FIXES (blocker yok). Düzeltilenler: (M1) hedef kullanılabilirliği gemide okuyabilen kişiye bağlandı; (M2) yönetici olmayan kişi hedefi için
görünürlük + onay testi; (m3) denetimde TargetUnavailable satırı ROLE sayılmıyor; (m4) Unknown önem kararı belgelendi; (m5) kapanan bildirimde bayat sorun
temizleniyor; (m6) UXF-10 notu, bu rapor, durum dosyaları, bildirim yardım sayfası; (m7) "retired role" çevirileri (tr/ar/hi/pt-BR) düzeltildi.
Açık (bu paket dışı, önceden var): menü v2 etiketlerinin çoğu TR dışında İngilizce; bileşen kopyalarında kod-anahtarlı ~310-390/dil EN'e eşit metin
(ör. de `badge_REVIEW_REQUIRED`); `problem.codes` ~180/dil; `NotificationGrid_copy` eski anahtarları; TR/EN PDF kılavuzları yeniden üretilmeli.

## Doğrulama (23.12.2026, yerel)
- .NET (repo içi SDK, Docker PG gerçek): API `Requirement=FINAL-CLEANUP-20261223` + `UXF-10` 6/6; adında Notification/Escalation/Notice geçen API testleri 27/27
  (mevcut bildirim, zamanlayıcı, due-notice ve UXF-10 testleri dahil); EndpointProfileRegistry/SerializableTransactionGuard/S1ScopeCoverage sınıfları 6/6;
  Persistence `FoundationModelParityTests` 1/1 (migration–model eşliği, gerçek DDL). Domain `FINAL-CLEANUP-20261223` + `UXF-10` 35/35.
- Python: critical_write_coverage, endpoint_profiles, environment_contract, pre_pilot_security_gate, s1_audit_contract, source_contracts, task_contracts 91/91 OK.
- Ön yüz: `npx tsc -b` hata yok; değişen ts/tsx için `eslint --max-warnings 0` exit 0; hedefli vitest (help, i18n, NotificationWorkspace,
  NotificationEscalationRules, code-label testleri) 14 dosya 1224/1224.
- OpenAPI `scripts/export_openapi.py` ile yeniden üretildi (1165 yol), `npm run generate:api` güncel.
- Playwright: DEFERRED. Tam vitest/tam .NET suite: DEFERRED → CI.
