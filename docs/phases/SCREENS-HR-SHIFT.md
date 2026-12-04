# SCREENS-HR-SHIFT: vardiya şablonu, vardiya planı ve gerçek devam kaydı

Dal: `feature/screens-hr-shift`, taban `integration/full-screens-3-20261204` (`aa1f4a44`). Durum: **AUTHORED_UNVERIFIED**. Derleme ve Docker istemeyen testler geçti. PostgreSQL testleri yazıldı, çalıştırılmadı (DEFERRED). Bağımsız QA ve CI yapılmadı.

Kaynak: 52.01 Rev6, paragraf 459-529 (şablon ve plan kuralları), 538-582 (devam kaydı), 588-598 (ortak kişi rezervasyonu), 599-782 (komutlar), 795 (saat politikası). 13.05 ayrı ekran kimliği vermediği için ekranlar `people-workspace` içinde bir bölümdür. Yeni ekran kimliği üretilmedi. İzlenen gereksinim etiketi: PLAN-1511-5201.

Teslim edilen zincir: şablon hazırlanır ve başka bir kişi onaylar; plan hazırlanır, başka bir kişi yayımlar ve plan yalnız yeni sürümle değişir; yayımlanmış vardiyanın gerçek saatleri girilir ve başka bir kişi doğrular. Kaynaktaki yaklaşık 45 komuttan 12 yazma ucuna karşılık gelen bölüm yapıldı.

## Ekranlar

| Ekran | Rota (`/app/people-workspace/...`) |
|---|---|
| Vardiya planları, yeni plan | `shifts` |
| Vardiya şablonları | `shifts/templates` |
| Plan kartı: vardiyalar, kişiler, çakışmalar, sürümler, geçmiş | `shifts/{planId}` |
| Devam kaydı: plan ve gerçekleşen yan yana | `shifts/{planId}/attendance` |

Metinler 17 dilde, rehber TR ve EN. Hiçbir vardiya durumu "hazır" rengi kullanmaz.

## Uçlar

Hepsi `/api/v1/hr` altında ve kiracı genelinde kapsamla çalışır. Okumalar NATIVE-READ-1, yazmalar NATIVE-COMMAND-1 profilindedir.

| Uç | operationId | Yetki |
|---|---|---|
| GET `/shift-templates` | HrListShiftTemplates | hr.shift.template.read |
| GET `/shift-rosters`, `/shift-rosters/{id}` | HrListShiftRosters, HrGetShiftRoster | hr.shift.roster.read |
| GET `/shift-rosters/{id}/attendance` | HrGetShiftAttendance | hr.shift.attendance.read |
| POST `/shift-templates`, PUT `/shift-templates/{id}` | HrCreateShiftTemplate, HrUpdateShiftTemplate | hr.shift.template.write |
| POST `/shift-templates/{id}/status` (Cancel) | HrChangeShiftTemplateStatus | hr.shift.template.write |
| POST `/shift-templates/{id}/decision` (Approve, Retire) | HrDecideShiftTemplate | hr.shift.template.approve |
| POST `/shift-rosters`, `/shift-rosters/{id}/revisions` | HrCreateShiftRoster, HrReviseShiftRoster | hr.shift.roster.write |
| POST `/shift-rosters/{id}/amendments` (AddShifts, RemoveShifts, Assign, Unassign) | HrAmendShiftRoster | hr.shift.roster.write |
| POST `/shift-rosters/{id}/status` (Submit, Withdraw, Cancel) | HrChangeShiftRosterStatus | hr.shift.roster.write |
| POST `/shift-rosters/{id}/decision` (Publish, Return) | HrDecideShiftRoster | hr.shift.roster.approve |
| POST `/shift-attendance`, PUT `/shift-attendance/{id}` | HrCreateShiftAttendance, HrUpdateShiftAttendance | hr.shift.attendance.capture |
| POST `/shift-attendance/{id}/decision` (Verify, Return, Annul) | HrDecideShiftAttendance | hr.shift.attendance.verify |

- `GET /hr/workspace` yanıtına `shifts` yetki nesnesi eklendi.
- S1 sözleşmesine 12 yazma eklendi: 345→357 rota, 335→347 kritik rota, 360→372 kritik işlem. Var olan girdi veya denetim zayıflatılmadı. `audit-command-vocabulary.json` aynı 12 işlemi içerir.
- OpenAPI, `api.d.ts` ve rota anlık görüntüsü üretilmedi; entegrasyonda üretilecek.

## Veri

Göç: `20261204091142_HrShift`. Tablolar: `hr.ShiftTemplates`, `hr.ShiftRosters`, `hr.Shifts`, `hr.ShiftAssignments`, `hr.ShiftAttendances`. `CK_HrStateChange` yeni konu türlerini kabul eder.

- Çakışma veritabanında da engellenir: kişinin yayımlanmış vardiyaları (`EX_HrShiftAssignment_Overlap`), aynı birimin planları (`EX_HrShiftRoster_Overlap`), doğrulanmış devam kayıtları (`EX_HrShiftAttendance_Overlap`).
- Onaylı şablon ve yayımlanmış plan değişmez. Değişiklik yeni sürümdür; yenisi yayımlanana kadar eskisi yürürlüktedir.
- Tohum verisi: şirket başına bir taslak şablon (SYN-SHIFT). Onay, yayım, atama veya devam kaydı üretilmez.

## Bağımsız QA'nın iki uyarısı

Dalga 3 reddindeki iki kalıp bu pakette baştan kapatıldı.

1. **Karar yalnız insan üyeliğiyle verilir.** Onay, yayım ve doğrulama, MoC ve varış kararlarıyla aynı yardımcıyı (`CertificateRenewalEndpoints.Human`) kullanır: tam olarak bir insan üyeliği gerekir. Yapay zekâ veya servis üyeliği bütün yetkilere sahip olsa da 403 `permission_denied` alır; yetki bayrakları ve `allowedActions` da kararı göstermez. Test: `Hr_shift_decisions_refuse_a_service_membership_that_holds_every_permission`.
2. **Yazarlar birikir.** Her kayıtta `Authors` listesi tutulur; düzenleyen herkes eklenir ve kimse silinmez. Kural kararda, `allowedActions` içinde ve veritabanı kısıtında (`NOT (karar veren = ANY("Authors"))`) uygulanır. Plan sürümünde içeriği değiştiren herkes yazardır. Üç kişilik testler şablonu, planı ve devam kaydını ayrı ayrı kapsar.

## Kararlar

- **Yasal sınır yok.** Çalışma süresi, mola, dinlenme, fazla mesai ve resmî tatil kuralı üretilmedi. Ekran bunları "Tanımlanmamış" olarak listeler ve bunun onay olmadığını yazar.
- **Günler elle seçilir.** Tatil takvimi olmadığı için tekrar üretimi yoktur.
- **Sunucu engeli.** Boş yer, vardiyasız plan, etkin olmayan istihdam, iki vardiyanın çakışması, onaylı izin, doğrulanmış devamsızlık ve gemi görevlendirmesi gönderimi ve yayımı durdurur. Yayım aynı denetimleri yeniden yapar.
- **Çakışma gizliliği.** İzin, devamsızlık ve gemi görevlendirmesi ayrı yetkilerle görünür; izin türü ve nedeni gönderilmez. Göremediğiniz türler adıyla yazılır; işaretsiz kişi "uygun" sayılmaz.
- **Saat.** Saatler şirketin saat dilimindedir. Saat değişiminde olmayan saat reddedilir, iki kez yaşanan saat için seçim istenir.
- **Gerçekleşen ayrıdır.** Plan hiçbir saati doldurmaz. Kayıt olmaması devamsızlık değildir. Bitişi boş kayıt doğrulanamaz. Hatalı kayıt geçersiz kılınır ve yeniden girilir.
- **Gemi çalışma ve dinlenme kaydı değildir.** `crew.work_rest` yazılmaz ve değiştirilmez. Kişinin gemi kaydı varsa çalışma ve dinlenme ekranına bağlantı verilir. Hiçbir adım gemi görevi veya hazırlık durumu yazmaz.
- **Teknik sınırlar (politika değildir):** plan en çok 62 gün, 200 vardiya, 1000 atama; tek komutta 62 öğe; devam kaydı başlangıcı vardiyadan en çok bir gün uzakta.

## Doğrulama

| Denetim | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | geçti, 0 hata, 0 uyarı |
| `dotnet-ef migrations has-pending-model-changes` | bekleyen model değişikliği yok |
| Domain.Tests (`Category=Integration` hariç) | 1851/1851 |
| Persistence.Tests (`Category=Integration` hariç) | 214/214 |
| Api.Tests (`Category=Integration` hariç) | 570/570 |
| `npm run typecheck`, değişen HR dosyalarında eslint | geçti |
| vitest: `src/help`, `src/i18n`, vardiya, izin, kişi, atama, `hr-api`, çalışma alanı araması, denetim ekranları ve sözlüğü | 26 dosya, 1268/1268 |
| `scripts/test_critical_write_coverage.py`, `test_endpoint_profiles.py`, `test_s1_audit_contract.py`, `test_i18n_untranslated.py` | 31, 6, 1 ve 4 test geçti |

**DEFERRED (Docker/PostgreSQL ister, CI'da çalışacak):**
- `HrShiftApiTests.cs`: beş senaryo.
- `HrPersistenceTests.Shift_plan_and_attendance_guards_hold_below_the_api` ve `PostgresSeedTests` sayıları (122/123).
- Göçün gerçek PostgreSQL üzerinde uygulanması.
- `S1ScopeCoverageTests` ve uç profillerinin gerçek sunucu üzerindeki denetimi.
- Tarayıcı (Playwright) yolculuğu ve ekran görüntüsü.

## Kritik yazmaların başarılı HTTP testi

Testler `DirectoryWorkspaceTests` sınıfının parçasıdır (`HrShiftApiTests.cs`) ve **DEFERRED** durumundadır; kapsama CI'da ölçülecek.

1. `Hr_shift_template_is_approved_by_a_third_person_after_two_authors_and_changes_only_by_a_new_version`
2. `Hr_shift_roster_is_planned_published_by_another_person_and_changed_by_a_new_version`
3. `Hr_shift_attendance_is_entered_for_a_published_shift_and_verified_by_a_person_who_never_changed_it`

| operationId | Test |
|---|---|
| HrCreateShiftTemplate | 1 |
| HrUpdateShiftTemplate | 1 |
| HrChangeShiftTemplateStatus | 1 |
| HrDecideShiftTemplate | 1 |
| HrCreateShiftRoster | 2 |
| HrReviseShiftRoster | 2 |
| HrAmendShiftRoster | 2 |
| HrChangeShiftRosterStatus | 2 |
| HrDecideShiftRoster | 2 |
| HrCreateShiftAttendance | 3 |
| HrUpdateShiftAttendance | 3 |
| HrDecideShiftAttendance | 3 |

## Kaynaktan sapmalar

- **588/598:** ortak kişi rezervasyonu (OperationControl, HR_SHIFT) yok. Yayım yalnız kara planını yayımlar; ortak takvim "Tanımlanmamış" görünür. Gemi ve karma vardiya bağlamı sunulmaz.
- **Onay ve yayım birleşik:** kaynaktaki ayrı APPROVED ve PUBLISHED adımları tek bağımsız "Yayımla" kararıdır.
- **568:** kişinin kendi beyanı (ACCEPT) alınamaz, çünkü hesap ile kişi arasında bağ yok. "Kayıtlı değil" görünür. Aynı nedenle vardiyada çalışan kişinin kendi kaydını doğrulaması algılanamaz; yalnız kaydın yazarları engellenir.
- **476/582:** doğrulanmış devam kaydı 58.04 çalışma ve dinlenme defteri değildir.
- **483/484/487/498:** kara pozisyonu kataloğu, mola kalıbı, tatil takvimi ve işyeri varlığı yok. Birim olarak departman veya tüm şirket kullanılır.
- **546:** yayımdan sonra onaylanan izin planı değiştirmez, yalnız çakışma olarak görünür.
- **795:** saat kaynağı politikası yok. Saatler elle girilir ve yuvarlanmaz.

## Yapılmayanlar

- Vardiya değişimi, kişinin kendi vardiyasını görmesi ve onaylaması, gelmedi (no-show) kaydı.
- Tekrarlayan vardiya üretimi, mola ve fazla mesai, çalışma süresi denetimi.
- Cihaz veya dosyadan saat aktarımı, bordro aktarımı, dönem kapatma.
- Doğrulanmış devam kaydında yeni sürüm; kayıt geçersiz kılınıp yeniden girilir.
- Başlamış vardiyada plan değişikliği.
- Bildirimler, dışa aktarma ve dayanak belgesinin dosya olarak bağlanması.
- Devam kaydı okuyan kişinin planı bulması için plan okuma yetkisi de gerekir; ayrı devam listesi yok.
