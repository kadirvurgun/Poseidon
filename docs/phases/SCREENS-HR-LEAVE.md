# SCREENS-HR-LEAVE: izin, izin bakiyesi ve gerçek devamsızlık (HR09 dilimi)

Dal: `feature/screens-hr-leave`, taban `integration/full-screens-3-20261204` (`34329baa`). Durum: **AUTHORED_UNVERIFIED**. Derleme ve Docker istemeyen testler geçti. PostgreSQL testleri yazıldı, çalıştırılmadı (DEFERRED). Bağımsız QA ve CI yapılmadı.

Kaynak: 52.01 Rev6 HR09. Paragraf 8 ve 345-401 (izin kuralları), 542 (neden kategorisi), 980-982 (ekran), 1403-1422, 1454-1511 (komutlar), 1515-1545 (devamsızlık). 13.05 ayrı ekran kimliği vermediği için ekranlar `people-workspace` içinde bir bölümdür. Yeni ekran kimliği üretilmedi. İzlenen gereksinim etiketi: PLAN-1511-5201.

## Ekranlar

| Ekran | Rota (`/app/people-workspace/...`) |
|---|---|
| İzin talepleri, yeni talep, talep kartı | `leave`, `leave/new`, `leave/new/{employmentId}`, `leave/{id}` |
| İzin türleri | `leave/types` |
| İzin bakiyesi (istihdam başına) | `leave/balance/{employmentId}` |
| Devamsızlıklar, yeni kayıt, kayıt kartı | `leave/absences`, `leave/absences/new`, `leave/absences/new/{employmentId}`, `leave/absences/{id}` |
| Kim yok: yedi günlük liste, plan ve gerçekleşen ayrı | `leave/away` |

Sorgu metni adres çubuğuna yazılmaz. Metinler 17 dilde, rehber TR ve EN. İstihdam kartından yeni talebe ve bakiyeye geçilir.

## Uçlar

Hepsi `/api/v1/hr` altında, `DirectoryRead` politikasında ve kiracı genelinde kapsamla çalışır. Okumalar NATIVE-READ-1, yazmalar NATIVE-COMMAND-1 profilindedir.

| Uç | operationId | Yetki |
|---|---|---|
| GET `/leave-types` | HrListLeaveTypes | hr.leave.read |
| GET `/leave-requests`, `/leave-requests/{id}` | HrListLeaveRequests, HrGetLeaveRequest | hr.leave.read |
| GET `/leave-balances?employmentId=` | HrListLeaveBalances | hr.leave.read |
| GET `/absences`, `/absences/{id}` | HrListAbsences, HrGetAbsence | hr.absence.read |
| GET `/away?from=&to=` (en çok 62 gün) | HrListAway | hr.leave.calendar.read |
| POST `/leave-types` | HrCreateLeaveType | hr.leave.type.write |
| POST `/leave-types/{id}/status` | HrChangeLeaveTypeStatus | hr.leave.type.write (onay ve kapatma: ayrıca hr.leave.type.approve) |
| POST `/leave-requests`, PUT `/leave-requests/{id}` | HrCreateLeaveRequest, HrUpdateLeaveRequest | hr.leave.write |
| POST `/leave-requests/{id}/status` (Submit, Withdraw, RequestCancel) | HrChangeLeaveRequestStatus | hr.leave.write |
| POST `/leave-requests/{id}/decision` (Approve, Reject) | HrDecideLeaveRequest | hr.leave.approve |
| POST `/leave-requests/{id}/cancellation` (ApproveCancel, RefuseCancel) | HrDecideLeaveCancellation | hr.leave.cancel.approve |
| POST `/leave-balance-entries` | HrCreateLeaveBalanceEntry | hr.leave.balance.write |
| POST `/leave-balance-entries/{id}/decision` | HrDecideLeaveBalanceEntry | hr.leave.balance.approve |
| POST `/absences` | HrCreateAbsence | hr.absence.capture |
| POST `/absences/{id}/status` (Cancel, RecordReturn) | HrChangeAbsenceStatus | hr.absence.capture |
| POST `/absences/{id}/decision` (Verify, Annul, VerifyReturn, RefuseReturn) | HrDecideAbsence | hr.absence.verify |

- `GET /hr/workspace` yanıtına `leave` yetki nesnesi eklendi. Üç izin okuma yetkisinden biri bu ucu ve menüyü de açar.
- S1 sözleşmesine 12 yazma eklendi: 315→327 rota, 305→317 kritik rota, 330→342 kritik işlem. Var olan girdi veya denetim değişmedi. İstemci denetim sözlüğü (`audit-command-vocabulary.json`) aynı 12 işlemi içerir.
- OpenAPI, `api.d.ts` ve rota anlık görüntüsü entegrasyon dalında üretildi.

## Veri

Göç: `20261204073953_HrLeave`. Tablolar: `hr.LeaveTypes`, `hr.LeaveRequests`, `hr.LeaveBalanceEntries`, `hr.Absences`. `CK_HrStateChange` dört yeni konu türünü kabul eder.

- Çakışma, veritabanında da engellenir: istihdam başına izin (`EX_HrLeaveRequest_Overlap`), kişi başına doğrulanmış devamsızlık (`EX_HrAbsence_Overlap`; ucu açık kayıt sonsuz sayılır).
- İkinci kişi kuralı, tek açılış bakiyesi ve tür-şirket bağı da veritabanı kısıtıdır.
- Kayıt silinmez. Gönderilmiş talebin tarihleri ve tamamlanmış kararlar değişmez.
- Denetim özetine izin türü, tarih, neden kategorisi ve dakika yazılmaz.
- Tohum verisi: şirket başına bir taslak izin türü, gemi istihdamı başına bir taslak talep. Onay, bakiye veya devamsızlık üretilmez.

## Kararlar

- **Yasal hak hesaplanmaz.** Kaynak, onaylı bir hak ve tahakkuk kuralı vermiyor. Bakiye yalnız şirketin girdiği ve ikinci kişinin onayladığı açılış kaydıyla vardır. Açılış yoksa bütün toplamlar `null` döner ve ekranda "tanımlı değil" yazar. Sıfır açılış, girilmiş bir yanıttır.
- **Çalışma dakikası beyandır.** Onaylı çalışma takvimi olmadığı için sistem gün veya saat hesaplamaz. Bakiye tutulan türde dakika gönderim için zorunludur.
- **Ayrı borç kaydı yoktur.** Bekleyen ve kullanılan dakikalar taleplerin kendisinden okunur. Aynı talep iki kez düşülemez, iptal yalnız kendi dakikalarını geri verir.
- **Onay ayrıdır.** Talebi açan, herhangi bir zamanda düzenleyen veya gönderen kişi karar veremez; sonradan başka biri kaydetse de eski düzenleyen yazar kalır. Her karar tek bir insan üyeliği ister. Onaylı izin ancak başlamadan ve ikinci kişinin onayıyla iptal edilir.
- **Plan ve gerçekleşen ayrıdır.** "Başlamadı, şu anda, geçmiş" yalnız takvim konumudur. Devamsızlık izin planından üretilmez; dönüşü ikinci kişi doğrulamadan bitiş yazılmaz.
- **Sağlık verisi tutulmaz.** Neden alanları kapalı ve tıbbi olmayan kodlardır. Kaynak neden kodu için değer yayımlamadığından kodlar tekniktir. Dayanak alanı boşluk kabul etmeyen kısa bir numaradır. İzin türü adı ve tür durum gerekçesi serbest metindir; ekranda hastalık yazılmaması istenir, ama sistem bunu denetleyemez.
- **Kim yok listesi** izin türünü, nedeni ve kaynağı göndermez. Kayıt kimliği yalnız o kaydı açabilen okuyucuya gider. İstihdam bittikten sonra başlayacak izin listede görünmez. Boş gün "herkes işte" demek değildir.
- **Gemi görevi etkilenmez.** Hiçbir adım atama, mürettebat görevi, hesap veya hazırlık durumu yazmaz.

## Doğrulama

| Denetim | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | geçti, 0 hata, 0 uyarı |
| `dotnet-ef migrations has-pending-model-changes` | bekleyen model değişikliği yok |
| Domain.Tests (`Category=Integration` hariç) | 1804/1804 |
| Persistence.Tests (`Category=Integration` hariç; `ApiSecurityAuditLiteralCodeTests` dahil) | 200/200 |
| Api.Tests (`Category=Integration` hariç; `EndpointProfileRegistryTests` dahil) | 558/558 |
| `npm run typecheck`, değişen HR dosyalarında eslint | geçti |
| vitest: `src/help`, `src/i18n`, izin, kişi, atama, `hr-api`, çalışma alanı araması | 1133/1133 |
| vitest: denetim ekranları ve sözlüğü | 75/75 |
| `scripts/test_critical_write_coverage.py`, `test_endpoint_profiles.py`, `test_s1_audit_contract.py`, `test_i18n_untranslated.py` | 31, 6, 1 ve 4 test geçti |

**DEFERRED (Docker/PostgreSQL ister, CI'da çalışacak):**
- `HrLeaveApiTests.cs`: beş senaryo (iki kişilik onay ve iptal, tür kuralları, bakiye, devamsızlık ve kim yok listesi, yetki ayrımı).
- `HrPersistenceTests.Leave_and_absence_guards_hold_below_the_api` ve genişletilen tohum testi; `PostgresSeedTests` sayıları (115→120, 116→121).
- Göçün gerçek PostgreSQL üzerinde uygulanması.
- `S1ScopeCoverageTests` ve uç profillerinin gerçek sunucu üzerindeki denetimi. Sayılar yalnız sözleşme dosyasından hesaplandı.
- Tarayıcı (Playwright) yolculuğu ve ekran görüntüsü.

## Kritik yazmaların başarılı HTTP testi

Kapı, her kritik yazma için `DirectoryWorkspaceTests` sunucusundan en az bir başarılı (2xx) istek ister. Testler bu sınıfın parçasıdır (`HrLeaveApiTests.cs`) ve **DEFERRED** durumundadır; kapsama CI'da ölçülecek. Denetimdeki komut adı, diğer `Hr*` yazmalarındaki gibi uç adından gelir ve `operationId` ile aynıdır.

1. `Hr_leave_request_is_submitted_decided_and_cancelled_by_two_people_without_touching_crew_duty`
2. `Hr_leave_started_leave_is_not_cancelled_and_type_rules_hold`
3. `Hr_leave_balance_exists_only_from_approved_company_entries`
4. `Hr_absence_is_a_separate_verified_fact_and_the_away_list_hides_type_and_reason`

| operationId | Test | Başarılı adım |
|---|---|---|
| HrCreateLeaveType | 1, 2, 3, 4 | tür oluşturma (`HrActiveLeaveType`) |
| HrChangeLeaveTypeStatus | 1, 2, 3, 4 | Active; 2 ayrıca Retired |
| HrCreateLeaveRequest | 1, 2, 3, 4 | taslak |
| HrUpdateLeaveRequest | 1, 3 | taslak düzenleme (PUT) |
| HrChangeLeaveRequestStatus | 1, 2, 3, 4 | Submit; 1 ve 3 ayrıca RequestCancel |
| HrDecideLeaveRequest | 1, 2, 3, 4 | Approve |
| HrDecideLeaveCancellation | 1, 3 | ApproveCancel; 1 ayrıca RefuseCancel |
| HrCreateLeaveBalanceEntry | 3 | Opening ve Adjustment |
| HrDecideLeaveBalanceEntry | 3 | Approve ve Reject |
| HrCreateAbsence | 4 | izne bağlı ve bağsız kayıt |
| HrChangeAbsenceStatus | 4 | RecordReturn |
| HrDecideAbsence | 4 | Verify ve VerifyReturn |

## HR09 içinde yapılmayanlar

- Kendi izin talebini açma (`hr.leave.self`). Hesap ile kişi arasında bağ yok. Aynı nedenle "izne çıkan kişi kendi iznini onaylayamaz" kuralı denetlenemez; yalnız kaydı hazırlayan kişi engellenir.
- Çalışma takvimi, resmî tatil, gün veya saat maliyeti hesabı ve önizleme/özet değeri.
- Yasal hak, tahakkuk, kıdem, devir, hesap dönemi ve avans izin.
- Onaylı iznin değiştirilmesi, başlamış izinde düzeltme ve erken dönüşte dakika iadesi.
- Dış bakiye kaynağı (`EXTERNAL_BALANCE`) ve bordro aktarımı.
- Dayanak belgesinin dosya olarak bağlanması; yalnız numara tutulur.
- Doğrulanmış devamsızlıkta yeni sürüm. Hatalı kayıt geçersiz kılınır ve yeniden girilir.
- Bildirim ve mürettebat planında izin uyarısı.
- İstihdam sonlandırılırken açık izinlerin kapatılması.

## Bağımsız QA düzeltmeleri (dalga 3, 04.12.2026)

- **F2:** `hr.LeaveRequests` taslağın bütün yazarlarını `Authors` alanında biriktirir. Karar komutu, `allowedActions` ve `CK_HrLeaveRequest_State` hepsini reddeder; yazar listesinden kimse çıkarılamaz. Göç: `20261204092035_CumulativeDecisionAuthors`.
- Diğer izin kayıtları incelendi. İzin türü, bakiye girişi ve devamsızlıkta içerik düzenleme yoktur. İptal isteği ve dönüş her seferinde yeni bir kişinin yeni beyanıdır; o beyanı yazan karar veremez. Bu kayıtlarda yazar listesi gerekmedi.
- **F3:** tür onayı ve kapatma, talep, iptal, bakiye ve devamsızlık kararları tek bir insan üyeliği ister (403 `human_actor_required`); yapay zekâ veya servis hesabına bu eylemler ve yetkiler sunulmaz. Taslak hazırlama açık kalır.
- Testler: `HrFoundationPolicyTests`, `HrAuthorshipStorageGuardTests`, `DecisionActorPolicyTests` (veritabanısız); `HrLeaveApiTests` içinde üç kişilik karar ve insan üyeliği senaryoları. PostgreSQL testleri yazıldı, çalıştırılmadı (**DEFERRED**).
