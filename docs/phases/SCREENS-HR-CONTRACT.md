# SCREENS-HR-CONTRACT: iş sözleşmesi, istihdam bitişi ve şirket geçişi (HR08, HR07, HR06 dilimleri)

Dal: `feature/screens-hr-contract`, taban `integration/full-screens-3-20261204` (`a0f0f5ef`). Durum: **AUTHORED_UNVERIFIED**. Derleme ve Docker istemeyen testler geçti. PostgreSQL testleri yazıldı, çalıştırılmadı (DEFERRED). Bağımsız QA ve CI yapılmadı.

Kaynak: 52.01 Rev6 HR06-HR08. Paragraf 49-52 (gün ve saat dilimi), 282-319, 971-979, 1041-1052, 1279-1328, 1360-1375. 13.05 ayrı ekran kimliği vermediği için ekranlar `people-workspace` içinde bir bölümdür. Yeni ekran kimliği üretilmedi. İzlenen gereksinim etiketi: PLAN-1511-5201.

## Ekranlar

| Ekran | Rota (`/app/people-workspace/contracts...`) |
|---|---|
| Sözleşmeler, yeni sözleşme, sözleşme kartı | kök, `/new`, `/new/{employmentId}`, `/{id}` |
| Sözleşme türleri | `/types` |
| Ayrılışlar, bitiş planı, plan kartı | `/leaving`, `/leaving/new`, `/leaving/new/{employmentId}`, `/leaving/{id}` |
| Şirket geçişleri, yeni geçiş, geçiş kartı | `/transfers`, `/transfers/new`, `/transfers/new/{employmentId}`, `/transfers/{id}` |

İstihdam kartı bu üç listeyi gösterir ve yeni kayda geçirir. Metinler 17 dilde, rehber TR ve EN. Sorgu metni adres çubuğuna yazılmaz.

## Uçlar

Hepsi `/api/v1/hr` altında, `DirectoryRead` politikasında ve kiracı genelinde kapsamla çalışır. Okumalar NATIVE-READ-1, yazmalar NATIVE-COMMAND-1 profilindedir.

| Uç | operationId | Yetki |
|---|---|---|
| GET `/contract-types` | HrListContractTypes | hr.contract.read |
| GET `/contracts`, `/contracts/{id}` | HrListContracts, HrGetContract | hr.contract.read |
| GET `/exit-plans`, `/exit-plans/{id}` | HrListExitPlans, HrGetExitPlan | hr.employment.read |
| GET `/transfers`, `/transfers/{id}` | HrListTransfers, HrGetTransfer | hr.transfer.read |
| POST `/contract-types` | HrCreateContractType | hr.contract.type.write |
| POST `/contract-types/{id}/status` | HrChangeContractTypeStatus | hr.contract.type.write (onay ve kapatma: ayrıca hr.contract.type.approve) |
| POST `/contracts`, PUT `/contracts/{id}` | HrCreateContract, HrUpdateContract | hr.contract.write |
| POST `/contracts/{id}/status` (Submit, Cancel) | HrChangeContractStatus | hr.contract.write |
| POST `/contracts/{id}/evidence` (VerifyEvidence, RejectEvidence) | HrDecideContractEvidence | hr.contract.verify |
| POST `/contracts/{id}/decision` (Activate, Return, Reject, ApproveEnd, RefuseEnd) | HrDecideContract | hr.contract.activate |
| POST `/contracts/{id}/end` | HrRequestContractEnd | hr.contract.write |
| POST `/exit-plans`, PUT `/exit-plans/{id}` | HrCreateExitPlan, HrUpdateExitPlan | hr.employment.write |
| POST `/exit-plans/{id}/status` (Submit, Apply, Withdraw) | HrChangeExitPlanStatus | hr.employment.write |
| POST `/exit-plans/{id}/decision` (Approve, Return, Cancel) | HrDecideExitPlan | hr.employment.approve |
| POST `/transfers`, PUT `/transfers/{id}` | HrCreateTransfer, HrUpdateTransfer | hr.transfer.write |
| POST `/transfers/{id}/status` (Submit, Apply, Withdraw) | HrChangeTransferStatus | hr.transfer.write |
| POST `/transfers/{id}/decision` (ApproveSource, ApproveTarget, Return, Cancel) | HrDecideTransfer | hr.transfer.approve |

- Yeni yetkiler: `hr.contract.read`, `.write`, `.verify`, `.activate`, `hr.contract.type.write`, `.type.approve`, `hr.transfer.read`, `.write`, `.approve`. Bitiş planı var olan istihdam yetkilerini kullanır.
- `GET /hr/workspace` yanıtına `contracts` yetki nesnesi eklendi.
- **Davranış değişikliği:** `POST /hr/employments/{id}/status` artık `Ended` hedefini her zaman `409 hr_exit_plan_required` ile reddeder. Önceden tek kişi istihdamı bitirebiliyordu.
- S1 sözleşmesine 16 yazma eklendi; sayılar 357 rota, 347 kritik rota, 372 kritik işlem oldu. Var olan girdi veya denetim değişmedi. `audit-command-vocabulary.json` aynı 16 işlemi içerir.
- OpenAPI, `api.d.ts` ve rota anlık görüntüsü üretilmedi; entegrasyonda üretilecek.

## Veri

Göç: `20261204084316_HrContractsAndMovements`. Tablolar: `hr.ContractTypes`, `hr.Contracts`, `hr.ExitPlans`, `hr.Transfers`. `CK_HrStateChange` beş yeni konu türünü kabul eder.

- `Authors` sütunu içeriği yazan ve değiştiren herkesi tutar. Onaylayanın bu listede olmaması veritabanı kısıtıdır.
- Bir istihdamda onaylı ana sözleşmeler çakışamaz (`EX_HrContract_Primary`, işlem sonunda denetlenir).
- Bir sözleşme sürümünün tek açık veya onaylı ardılı, bir istihdamın tek açık bitiş planı ve tek açık geçişi olabilir.
- İçerik yalnız taslakta değişir. Kapanmış kayıt hiç değişmez. Kayıt silinmez.
- Denetim özetine belge numarası, tarih ve neden yazılmaz.
- Tohum verisi: şirket başına bir taslak sözleşme türü, gemi istihdamı başına belgesiz bir taslak sözleşme. Onay, bitiş planı veya geçiş üretilmez.

## Kararlar

- **Yazan onaylamaz.** Kural son düzenleyeni değil, herhangi bir sürümü yazan veya değiştiren herkesi kapsar. Yenileme ve düzeltme önceki sürümün yazarlarını devralır. Geri çekilmiş onaylı bir planın yerine açılan plan da devralır. Sözleşme bitişini daha önce istemiş biri, başkasının yinelediği isteği onaylayamaz.
- **Onaylı sürüm değişmez.** Yenileme ve düzeltme yeni satırdır. Onaylandığı işlemde eski sürüm "yerine yenisi geçti" olur ve yalnız yürürlükteki son günü kısalır.
- **Belge yalnız numaradır.** Kaynak türü ve boşluksuz kısa numara tutulur. Numara olmadan gönderim, ikinci kişi doğrulamadan onay reddedilir.
- **Bildirim günü varsayılmaz.** Sözleşme türünde boşsa ekranda "yapılandırılmadı" yazar. Kaynaktaki `hr.contract.notice_days` parametresi (varsayılan 30) `contracts/parameters.v1.json` içinde NOT_IMPLEMENTED olduğundan kullanılmadı. Yasal bildirim süresi ve tazminat hesaplanmaz.
- **Sözleşmenin süresi geçmesi veya bitmesi istihdamı bitirmez.** "Süresi geçti" okuma sırasında hesaplanır; arka plan görevi yoktur.
- **Saat dilimi varsayılmaz.** Günler şirketin İK saat diliminde okunur ve dilim sözleşmeyle saklanır. Şirkette dilim yoksa `422 hr_reference_incomplete`.
- **Bitiş hiçbir bağlı kaydı kapatmaz.** Açık izin, devamsızlık, atama, çıkışı olmayan giriş ve sözleşme listelenir. Okuyucunun göremediği kayıt yalnız sayı olarak görünür. Yalnız bitişten sonra süren onaylı atama adımı engeller.
- **Onaylanan liste uygulanan listedir.** Plan, gönderildiği andaki bağlı kayıtların özetini taşır. Liste değişirse onay ve uygulama `hr_impact_changed` ile reddedilir; plan geri gönderilir.
- **Bitişi bir kişi uygular.** Onaydan sonra ve bitiş zamanı geldiğinde "Uygula" adımı gerekir.
- **Geçiş tek işlemdir.** Eski istihdam biter ve yenisi aynı anda başlar. Ayrılınan ve geçilen şirket için iki farklı kişi onaylar. Kontrol listesi numarası gönderim için zorunludur.
- **Gemi görevi etkilenmez.** Hiçbir adım atama, mürettebat görevi, izin bakiyesi, hesap veya hazırlık durumu yazmaz.

## Kaynaktan sapmalar

- Kaynaktaki LEAVING durumu istihdamda tutulmaz; açık bitiş planından anlaşılır.
- Geçiş yalnız şirketler arasındadır. Aynı şirket içi geçiş `hr_transfer_same_company` ile reddedilir: kişi-birim atamasını tutan bir depo yok, bu yüzden `targetOrgAssignmentId` girilemez.
- Kaynak neden kodu ister ama değer yayımlamaz. Kodlar betimleyicidir ve hukuki dayanak değildir.
- Yetkiler kiracı genelindedir. Onaylayanın hangi şirkete bağlı olduğu kanıtlanamaz; yalnız iki farklı kişi olduğu denetlenir.
- Kaynaktaki bitiş listesinde olan departman rolü ve sistem erişimi gösterilemiyor. Departman rolü kişi bazında tutulmuyor, hesap kişiye bağlı değil. Ekran ikisinin ayrıca kontrol edilmesini söyler.

## Doğrulama

| Denetim | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | geçti, 0 hata, 0 uyarı (ilk deneme yeni test dosyasındaki bir null uyarısında durdu, düzeltildi) |
| `dotnet ef migrations has-pending-model-changes` | bekleyen model değişikliği yok |
| Domain.Tests (`Category=Integration` hariç) | 1845/1845 |
| Persistence.Tests (`Category=Integration` hariç) | 210/210 |
| Api.Tests (`Category=Integration` hariç) | 571/571 |
| `npm run typecheck`, değişen HR dosyalarında eslint | geçti |
| vitest: HR ekranları, atama, çalışma alanı araması, denetim, `src/help`, `src/i18n` | 1222/1222; son metin ve rehber değişikliğinden sonra sözleşme ekranı, `src/help` ve `src/i18n` yeniden 1084/1084 |
| `scripts/test_critical_write_coverage.py`, `test_endpoint_profiles.py`, `test_s1_audit_contract.py`, `test_i18n_untranslated.py` | 31, 6, 1 ve 4 test geçti |

**DEFERRED (Docker/PostgreSQL ister, CI'da çalışacak):**
- `HrContractApiTests.cs`: beş senaryo.
- `HrPersistenceTests.Contract_exit_and_transfer_guards_hold_below_the_api` ve genişletilen tohum testi; `PostgresSeedTests` sayıları (125 ve 126).
- Göçün ve `EX_HrContract_Primary` kısıtının gerçek PostgreSQL üzerinde uygulanması.
- `S1ScopeCoverageTests` ve uç profillerinin gerçek sunucu üzerindeki denetimi. Sayılar yalnız sözleşme dosyasından hesaplandı.
- Tarayıcı (Playwright) yolculuğu ve ekran görüntüsü.

## Kritik yazmaların başarılı HTTP testi

Testler `DirectoryWorkspaceTests` sınıfının parçasıdır (`HrContractApiTests.cs`) ve **DEFERRED** durumundadır; kapsama CI'da ölçülecek.

1. `Hr_contract_is_prepared_checked_and_approved_by_people_who_never_wrote_it`
2. `Hr_contract_renewal_correction_and_end_keep_every_approved_version`
3. `Hr_exit_plan_ends_only_the_employment_and_leaves_open_leave_open`
4. `Hr_exit_plan_is_blocked_by_an_approved_assignment_and_hides_what_the_reader_may_not_see`
5. `Hr_transfer_needs_two_other_people_and_switches_both_employments_at_one_instant`

| operationId | Test | Başarılı adım |
|---|---|---|
| HrCreateContractType | 1, 2 | tür oluşturma (`HrActiveContractType`) |
| HrChangeContractTypeStatus | 1, 2 | Active |
| HrCreateContract | 1, 2 | ilk sözleşme; 2 ayrıca yenileme ve düzeltme |
| HrUpdateContract | 1 | taslağı ikinci kişi düzenler (PUT) |
| HrChangeContractStatus | 1, 2 | Submit; 2 ayrıca Cancel |
| HrDecideContractEvidence | 1, 2 | VerifyEvidence |
| HrDecideContract | 1, 2 | Activate; 2 ayrıca Return, RefuseEnd, ApproveEnd |
| HrRequestContractEnd | 2 | bitiş isteği |
| HrCreateExitPlan | 3, 4 | taslak plan |
| HrUpdateExitPlan | 3 | taslağı ikinci kişi düzenler (PUT) |
| HrChangeExitPlanStatus | 3, 4 | Submit; 3 ayrıca Apply, 4 ayrıca Withdraw |
| HrDecideExitPlan | 3, 4 | Return ve Approve; 4 ayrıca Cancel |
| HrCreateTransfer | 5 | taslak geçiş |
| HrUpdateTransfer | 5 | kontrol listesi numarası (PUT) |
| HrChangeTransferStatus | 5 | Submit ve Apply |
| HrDecideTransfer | 5 | ApproveSource ve ApproveTarget |

## Yapılmayanlar

- Ücret, banka, kimlik numarası, sağlık verisi ve bordro. Bunlar için korumalı bir depo ve yetki yok.
- Sözleşme dosyasının yüklenmesi. Var olan dosya deposu gemiye bağlıdır.
- Aynı şirket içinde departman, pozisyon veya yönetici değişikliği.
- Departman rolünün, hesabın ve sistem erişiminin bitişte izlenmesi.
- Devir teslim ve geçiş kontrol listesinin içeriği; yalnız numarası tutulur.
- İzin bakiyesinin geçişte aktarılması veya ödenmesi.
- Süresi yaklaşan sözleşme için bildirim ve zamanı gelince kendiliğinden uygulama.
- Sona ermiş istihdamı yeniden açma. Dönen kişi için yeni istihdam açılır.
- Sözleşme ile geçişin birbirine bağlanması: yeni şirketteki sözleşme ayrıca hazırlanır.
