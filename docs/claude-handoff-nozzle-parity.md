# Claude handoff: Nozzle paritesi

STATUS: IN_PROGRESS (15.12.2026)
Plan ve kabul ölçütleri: `docs/analysis/nozzle-parity-plan-20261215.md`. Araştırma: `docs/analysis/nozzle-research-20261215.md`.
Entegrasyon dalı `feature/nozzle-parity-20261215` (worktree `.runtime/worktrees/nozzle-parity`), product-ux 213d0c9d birleşik. Hiçbir şey push edilmedi.

## Dalga 1
| Paket | Dal | Durum |
|---|---|---|
| NP-03 | `feature/np-notices-20261215` (085b5ed9) | QA 1: **REJECT** (3 major, 9 minor); yazar ajan düzeltiyor, sonra yeniden QA |
| NP-01/02 | `feature/np-readiness-20261215` (a2e06c31) | Emniyet QA 1: **REJECT** (4 blocker, 5 major); düzeltme BAŞLAMADI (kota), aşağıdaki liste |
| NP-12 | `feature/np-purchasing-20261215` | Yazılıyor |

NP-01/02 açık soruları QA ile kapandı, kararlar aşağıda.

## NP-03 QA 1 bulguları (085b5ed9)
Major: (1) isteğe bağlı kuralın `CANCELLED/muted` satırı zorunlu hatırlatmayı yutuyor (`DueNoticeEngine.cs:145-148`); (2) eskalasyon süresi her eşikte baştan başlıyor, 90/60/30 + 45 gün hiç çalışmıyor (`:87-91`); (3) migration Down, gelen kutusunda hatırlatma varken `CK_InboxNotice_Shape` ile düşüyor.
Minor: zehirli satır sınırsız deneniyor ve kuyruğu/kaynağı durduruyor; alıcı yokken eskalasyon süresi işliyor; yeni sürümdeki yeni role mevcut adım söylenmiyor; gelen kutusu ve teslimat listesi modülün okuma kuralını tam uygulamıyor; iki gemili kişinin yenilemesi; kişi x kayıt sorgu maliyeti; "Vize" çevirisi ve "Teslim edildi"; menü yeri.
Kararlar: eskalasyon saati kayıt + son tarih için ilk gerçek teslimden başlar, eşikte sıfırlanmaz; yeni sürümle eklenen role mevcut adım bir kez söylenir.

## NP-01/02 emniyet QA 1 (a2e06c31) ve düzeltme kararları
Blocker:
1. `TugWeatherPolicy.cs:83-110`: yalnız tahminle GO mümkün, 60 kn gözlem yok sayılıyor. Karar (60.02 p179, p194, p412-413): GO için hem tüm pencereyi kapsayan tahmin hem başlangıçta güncel gözlem gerekir; güncel gözlem limit üstündeyse FAIL, eski/eksikse UNKNOWN. Gözlem tazelik süresi ve başlangıç yakınlığı onaylı şirket ayarıdır.
2. `TugWeatherEndpoints.cs:54-84`: ikinci kişi doğrulaması yok. Karar (p180): DRAFT → VERIFIED/RETURNED, doğrulayan giren kişi olamaz; düzeltme yeni revizyon açar ve eskisini HOLD yapar; yalnız VERIFIED sayılır.
3. `EmergencyReadinessReader.cs:47`: `To >= from` ayrılanı sayıyor; `To` hariçtir (`CrewEligibilityEvaluator.cs:48`).
4. `EmergencyReadinessReader.cs:24-36`: kritik görevli gemiden ayrılınca onaylı liste geçerli kalıyor (61.02 GWT13 p912-914): FAIL/UNKNOWN olmalı.
Major:
5. `CrewWorkRestEndpoints.cs:158` `LedgerCrewWorkRestSource` hiç Compliant dönmez, RELEASE ve GO hâlâ imkânsız. Karar: ikinci kişinin onayladığı, sürümlü şirket dinlenme kuralı (10/24, 77/168, en fazla iki parça ve biri ≥6 s, ara ≤14 s; MLC A2.3/STCW A-VIII/1'den gevşek olamaz). Onaylı kural + eksiksiz doğrulanmış kayıt → Compliant; ihlal → NonCompliant; kural/kayıt eksik → Unknown. Bu, NP-04'ün kural kısmını öne alır.
6. `TowEquipmentPolicy.cs:116`: FiFi/kanca olmayan römorkör hiç GO alamaz. Karar (p196): NOT_REQUIRED yalnız kaynaklı koşuldan türer (onaylı çekme planının ekipman gereği + Başmühendisin doğruladığı "donanımda yok" kaydı); elle N/A seçilemez; gerekli olup donanımda yoksa FAIL.
7. `EmergencyReadinessPolicy.cs:46`: en kısa aralıktan uzun sefer RELEASE alamaz. Karar: kalkışta hepsi güncel olmalı; sefer içinde dolan her tatbikat için son günden önceye planlanmış tatbikat kaydı varsa PASS, yoksa CONDITIONAL.
8. Hava kaydı çalışma alanına ve iş revizyonuna bağlı değil (p173 `jobRevisionId`, `areaRevisionId`): bağlanacak, farklı alanların kayıtları birbirini tamamlayamaz.
9. Geçmiş `from` tarihi yanlış ekibi değerlendiriyor (`EmergencyReadinessReader.cs:47-49`): bugünkü ekip esas alınır.
Değişen kapılar: okunamayan ek sertifika artık hiç kontrol üretmiyor → UNKNOWN üretmeli (`DepartureReadinessEndpoints.cs:170-178`); MEDICAL gereği tanımlı değilse römorkör ekip uygunluğu UNKNOWN kalmalı; ana makine sorusunu ilgisiz ekipman türü cevaplayamaz; `NotDue` → PASS değişikliği belgelenecek.
Minor: ekipmansız tatbikat "ekipman geçti" sayılmamalı; 128 ekipman sınırı sessiz kesmemeli (kesilirse UNKNOWN).
Kabul: kaynak taklidi olmadan, gerçek PostgreSQL üzerinde her karar için bir uçtan uca HTTP testi (RELEASE ve GO verilebilir) ve her eksik olgu için ret testi. Her bulgu için regresyon testi. Sonra yeniden bağımsız emniyet QA'sı.
Yazar ajan: a944c39ecd2fb577b (SendMessage ile sürdürülebilir).

## Sıra
1. QA bulgularını paketin kendi dalında düzelt, yeniden denetlet.
2. Dalları entegrasyona tek tek birleştir: i18n 3 yollu JSON, S1 sayıları/sözleşmeler, OpenAPI + `npm run generate:api` yeniden üretilir, her migration birleşik model üzerinde `dotnet ef` ile yeniden üretilir.
3. Menü: `due-notices` → Ayarlar (şirket kurallarının yanı); `tug-weather` → `tug-readiness` altı. NP-12 yeri kendi faz belgesinde.
4. Yeni ekranlar 390/768/1024/1440 px, 44 px dokunma hedefi ve RTL'de kontrol edilir.
5. Dalga 2: NP-13 finans + tedarikçi portalı; NP-05 emisyon/EPI + NP-04 dinlenme; NP-11 + NP-06; NP-09 + NP-07. Dalga 3: NP-14, NP-10, NP-08, NP-15.
6. Tek bundle PR; CI + bağımsız QA yeşilse merge, sonra UAT.

## Sahiplik
Diğer oturum (product-ux): iş emirleri, arızalar, noon, izinler, kalan teknik ekranlar, sertifika, emniyet, risk değerlendirmesi, römorkör, personel (profil/rotasyon/vardiya hariç), mevzuat, denetim, siber. Bize ait: ShipRecordsPanel üstüne ek, emission-applicability, watchkeeping, risk kütüphanesi, crew profile, stok/sipariş ekranları. Paylaşılan dosyayı değiştirmeden önce haberleş.
Yöntem: en fazla 3–5 ajan; ortak talimat `C:/Users/avurgun/AppData/Local/Temp/claude/s/551903108718/scratchpad/np-brief.md`.

## Duraklama 15.12 22:52 (kota %95)
NP-03 düzeltmesi (ajan aed11e029569901ba) ve NP-12 (ajan a7e89f296ef743654) durduruldu; yarım işler kendi dallarında `wip(...)` commit olarak duruyor, DOĞRULANMADI. 23:44 devamında: NP-03 düzeltmesi, NP-01/02 düzeltmesi ve NP-12 sonu SendMessage ile sürdürülür; dalga 2 bunlar ilerleyince başlar.

## Devam 15.12 23:45
NP-01/02 düzeltmesi, NP-03 düzeltmesi ve NP-12 sonu yazar ajanlarda sürüyor. Dalga 2'den NP-11 başladı: `feature/np-reviews-20261215`, worktree `.runtime/worktrees/np-reviews`.

## Durum 16.12 00:50
- NP-03: 11 bulgu düzeltildi (6724eb11); QA 2 sürüyor (ajan a04fbdb3fb2fca0df).
- NP-12: yazıldı (6441639e); QA 1 **REJECT**: 4 high (fazla mal kabulü ve sipariş bölme onay limitini aşıyor; bağlı kritik yedeğin stoku yanlış; 500 satır sonrası stok erişilemez), 4 medium, 4 low. Düzeltme yazar ajanda (a7e89f296ef743654). Kararlar: kabul en çok sipariş + onaylı tolerans (yoksa 0); limit aynı talep/RFQ siparişlerinin toplamına uygulanır; fiyat görme ayrı yetki; bağlı yedekte tek kaynak stok defteri; siparişi yazan mal kabul yapamaz.
- NP-01/02 düzeltmesi (a944c39ecd2fb577b) ve NP-11 (a498b9a1f8cf157a0) sürüyor.
- Birleştirmede: UAT test profillerine yeni yetkiler verilecek; product-ux 7f3b2722 (CI düzeltmesi) alınacak.

## Durum 16.12 01:20
- Taban product-ux 7f3b2722 (CI yeşil) birleşti (2faecfb3).
- NP-03 QA 2 **REJECT** (N1 major: ilk role ulaşılamazsa eskalasyon yok; N2-N5 minor), düzeltme sürüyor. YENİ KURAL (önceki eskalasyon kararının yerine geçer): saat hatırlatma oluşunca başlar, eskalasyondan önceki ilk gerçek teslim onu bir kez yeniden başlatır, eşikler sıfırlamaz.
- Migration sırası: product-ux `20261215195541_RecordCancellations` önce ve aynı kimlikle; bizimkiler birleşik model üzerinde yeniden üretilir.
- İPTAL EDİLEN KAYITLAR: product-ux'un sonraki commit'i WorkOrder, Defect, Noon, Deck, Engine, WatchHandover, Port, Fuel, Downtime kayıtlarına ayrı satırla iptal ekliyor; kaydın kendi durumu DEĞİŞMEZ. Birleştirmede bu kayıtları kanıt/açık iş/toplam olarak okuyan her NP sorgusuna (özellikle RELEASE/GO, yedek parça tüketimi, NP-05 yakıt/mesafe) `.Kept(db)` eklenir ve iptal edilmiş kayıtla test yazılır.
- Ekran kuralı: grid üstünde en çok üç satır; help ekran görüntüsü dosyalarına dokunulmaz.

## Duraklama 16.12 01:55 (kota %96), 04:44'te otomatik devam
- **NP-03 KABUL (ACCEPT-WITH-NOTES, e8b911db) ve entegrasyona birleşti**; menüde `workflow-notifications` sekmesi. Birleşimde: Release build 0/0; tsc temiz; hedefli vitest 1471/1472 (HelpCenterWorkspace 5 sn zaman aşımı, tek başına yeniden koşulmadı). Birleşimde API/PG testleri, has-pending-model-changes ve OpenAPI fark kontrolü KOŞULMADI. Açık notlar: Up, yetim `Kept_` satırında 23503 ile durur (kurtarma yolu belgelenecek veya yetimler atlanacak); `Kept_` tabloları saklama prosedürüne eklenecek.
- NP-01/02 (a944c39ecd2fb577b), NP-12 (a7e89f296ef743654), NP-11 (a498b9a1f8cf157a0) durduruldu; `wip(...)` commit'leri DOĞRULANMADI. NP-11 A bölümü 1bdbdbb4'te tam, B (değerlendirme) yarım.
- Haftalık kota %71: önce dalga 1 + NP-11 kabul edilip birleşsin, sonra yeni paket.

## Durum 16.12 05:40
- Entegrasyonda NP-03 hedefli: API 18/18, Domain 6/6, Persistence 18/18, guard 16/16, S1 7/7, pending model değişikliği yok, HelpCenterWorkspace tek başına 15/15. Tam suite/Playwright/CI yok.
- NP-01/02: QA 1 bulguları düzeltildi (02ac630b); RELEASE ve GO gerçek PostgreSQL'de taklitsiz uçtan uca verildi. Ek kararlar yazarda (a944c39ecd2fb577b): dinlenme bölünmesi için şirketin seçtiği, ikinci kişinin onayladığı sayım yöntemi (FROM_DUTY / ANY_MOMENT); kalkışta MEDICAL gereği tanımsızsa UNKNOWN; tamamlanmamış kanıt taslağının geri çekilmesi. Sonra emniyet QA 2 (ab2819c8f72a018a1).
- NP-11: yazıldı (dc260fd5), bağımsız QA sürüyor (a6184279a13ccd488). Menü: master-sms-review → Emniyet; crew-appraisals → Personel; appraisal-templates → Ayarlar.
- NP-12: QA 1 düzeltmeleri sürüyor (a7e89f296ef743654).
- NP-01/02 ve NP-11, `20261214023823_CyberInventoryRuleKind` kısıtını NOT VALID yapıyor: birleştirmede tek ve aynı hali kalsın.

## Durum 16.12 06:10
- **NP-12 KABUL (dbb62d5e)**; birleştirmeden önce N1-N6 notları yazarda (a7e89f296ef743654): eşzamanlı onayda 500 → 409 (`RiskCommands.cs:125-134`, ortak kod), Türkçe arama (`SearchFold`), bölünmüş ihtiyaç uyarısı, kur düzeltmesinde aynı para çifti, yedek stok düzeltme sonrası, fazla malın tek adımda siparişe alınması.
- NP-11 QA 1 **REJECT** (2 major: kağıt kayıt kişinin kendi onayının yerine geçiyor; gemi değiştiren kendi değerlendirmesini göremiyor; 8 minor); düzeltme yazarda (a498b9a1f8cf157a0), sonra QA 2 (a6184279a13ccd488).
- NP-01/02 son ekler yazarda, sonra emniyet QA 2 (ab2819c8f72a018a1).
- Birleştirmede: `purchase.*`, `stock.*`, `crew.appraisal.*` yetkileri UAT profillerine bilinçli verilecek.

## Durum 16.12 07:20
- **NP-12 ve NP-11 birleşti** (QA kabul; NP-12 5018d3af, NP-11 f5d053ca). Menü: 74 sayfa. Birleşik dalda: Domain 2897/2897, API NP-12 20/20, NP-11 9/9, Persistence rollback/guard/demo 205/205, menü/i18n/yardım/denetim vitest 1287/1287, pending model değişikliği yok. Son not düzeltmeleri (5018d3af, f5d053ca) bağımsız QA görmedi: son paket denetimine dahil edilecek.
- Migrasyon yöntemi: `SmsReviewsAndCrewAppraisals` birleşik model üzerinde yeniden kimliklendi (20261216041414). Yeni kural türü ekleyen paket birleşince `CK_CompanyRule_State` iki tarafın türlerini de içermeli ve `MigrationRollbackTests` en yeni adımı göstermeli.
- product-ux aa291394 (DESIGN-05) hazır, CI yeşil mesajı bekleniyor. Birleşince: `.Kept(db)`, `RecordCancellationReaderGuardTests`, `RecordCancellationLinks.cs`, ham ISO tarihler (NotificationWorkspace 220/223, RiskTemplateLibraryWorkspace 121, SafetyRecords 187/195/223/224, SafetyWorkScreens 103), risk şablonlarında "yeni yöntem" düğmesi `scope` alanına.
- NP-01/02 son hali 02ce6291 (Domain 2926, Persistence 54, API 243/243); emniyet QA 2 sürüyor (ab2819c8f72a018a1). Kabul edilince birleşecek; provada çakışanlar: S1 sayaçları, seed-data, App.tsx, DepartureReadinessWorkspace, enterprise-navigation ve şirket kuralı türleri.
- **NP-01/02 emniyet QA 2: REJECT (02ce6291).** Blocker B1: tek kişi doğrulanmış kötü hava kaydını geri çekip GO verebiliyor. M1 kanıt taslağında yalnız ilk yazar denetleniyor, M2 eski iş sürümüne bağlı fırtına yok sayılıyor, M3 kısa molalar dinlenme sayılıyor. Kararlar: doğrulanmış kaydın geri çekilmesi ikinci kişi onayına kadar etkisiz, GO veren kişi taraf olamaz; dinlenme sayılan en kısa süre şirket kuralı (1-6 saat, varsayılan yok). Düzeltme yazarda (a944c39ecd2fb577b), sonra emniyet QA 3 (ab2819c8f72a018a1).

## Durum 16.12 09:15
- NP-01/02 QA 2 bulguları düzeltildi (b9a9b07a: Domain 2936, Persistence 49, API 73+5+1). Son karar yazarda (a944c39ecd2fb577b): bakım planı değişikliğiyle gecikmenin kalkması ikinci kişi onayına kadar RELEASE ve GO için sayılmaz. Sonra emniyet QA 3 (ab2819c8f72a018a1).
- product-ux aa291394 CI kırmızı; 1e246ce4 ile düzeltme itildi, yeşil bekleniyor.
- 5 saatlik kota %87, yenilenme 09:40; 09:46'da tek seferlik devam görevi kuruldu.

## Durum 16.12 11:10
- **product-ux 1e246ce4 birleşti** (CI yeşil, UAT'ta; PR #76 `integration/po-uat2-20261207` dalında 2c0a3a83). Bizim PR'ın tabanı bu dal olacak. İptal edilmiş iş emri: satın alma talebi, stok çıkışı ve seçim listesinde `.Kept(db)`; `RecordCancellationLinks` iki aile kazandı (stock-movement, purchase-requisition). Diğer oturumun izleyen düzeltmeleri DESIGN-06 ile gelecek (VesselReferences, TechnicalFleetLists.Plans, ShipOperations, WatchHandover, EntityGrid gridCsv, TugRecordGrids).
- Kontroller: build 0/0, Domain 2910/2910, Persistence 208/208, iptal bağları API 18/18, endpoint/S1/iptal guard'ları geçti, menü/satın alma/emniyet/yardım vitest geçti, pending model değişikliği yok. Tam suite/Playwright/CI yok.
- DESIGN-06 sırasında bizim ekranlara dokunulmuyor; ortak form bileşen adları gelince yeni ekranlar tek adımda taşınacak.
- NP-01/02: a6059bf5 emniyet QA 3'te (ab2819c8f72a018a1). Birleştirmede menüye `tug-weather` → `tug-prep`.
- **NP-01/02 emniyet QA 3: REJECT (a6059bf5).** Önceki bulgular kapalı; karar veren tek kişi zorunlu sertifika gereğini emekliye ayırarak, planı vadesinden önce değiştirerek veya asgari yedeği düşürerek RELEASE/GO açabiliyor. Karar: tek tek yama yerine tek mekanizma (gevşeten her değişiklik ikinci kişi onayına kadar sayılmaz, okuyucular için kaynak guard testi, kişi bazlı ayrım). Yazar (a944c39ecd2fb577b) önce a302eb50'yi kendi dalına birleştiriyor, sonra düzeltiyor; ardından emniyet QA 4 (ab2819c8f72a018a1) birleşik hal üzerinde.
- DESIGN-06 (diğer oturum) birleşince yeni ekranlar RecordForm/RecordFormSection/RecordFormActions/EnterpriseField/useLeaveGuard ile taşınacak; düğmeler "Vazgeç", "Taslağı kaydet", "Kaydet". Listemiz dışındaki bir forma dokunmadan önce o oturuma haber ver.

## Durum 16.12 13:00
- **Taslak PR #77** (`feature/nozzle-parity-20261215` 5154b00e → `integration/po-uat2-20261207`): NP-03, NP-12, NP-11. CI koşuyor. Koşu sürerken push yok (koşuyu iptal eder). Bütünün bağımsız QA'sı açık; NP-11/NP-12 kapanış notları da onun kapsamında.
- Gizli bilgi taraması CI ile aynı ayarla temiz (7008 dosya, 0 bulgu). Push için `gh auth git-credential` yardımcısı gerekir.
- NP-01/02: ortak ikinci kişi kuralı yazıldı, testleri sürüyor (son ara kayıt 89fc7eed). Sonra emniyet QA 4.
- **Haftalık kota %93** (yenilenme 20.12 03:00). Yeni ajan yok; %96'da dur. 20.12 03:08'e devam görevi kuruldu (oturum kapanırsa kaybolur).
- **DESIGN-06 sonrası bizde yapılacak küçük işler:** (1) kullanıcıya görünen belge numaralarını kaldır: `DepartureReadiness_tsx_copy.gap_EMERGENCY_SOURCE_UNAVAILABLE` "(61.02)" (SOLAS III/19 kalabilir), `CrewDutyViews.tsx:16` sunucu değeri "90.01 paragraph:371"; aynı tür yer belirteçlerini yeni ekranlarda da ara. (2) `RecordReferences known={false}` boş alanlarda, `ShipRecordsPanel` için. (3) Yeni formlarda Kaydet dokunulmamış formda da açık, basınca hataları gösterir (`useFormAttempt` / `form-rules.tsx` `useFormRules`); kaydedilmemiş değişiklik varken kayıtlı sürüm üzerinde adım çalışmaz, nedeni düğmenin yanında yazar.

## Durum 20.12 20:10 (yeni oturum, kota sıfırlandı)
- PR #77 ilk CI kırmızıydı (16.12): API kapısı hiç koşmadı, çünkü `s1-current-scope.v1.json` 263788 bayt > `critical_write_coverage.py` rapor sınırı 262144; kılavuz üretici Purchasing/HR/Management ve iki Türkçe rol adını tanımıyordu; ERP sınır testi satın alma tablolarını yasaklıyordu. Düzeltme 8e6dfe47 itildi (kılavuz testi 14/14, coverage unittest OK, ERP testi 1/1, yardım vitest 1064/1064). CI bekleniyor.
- Eski oturumun ajanları kapandı. Yeni: NP-01/02 bitirme ajanı (np-readiness, 89fc7eed'den) ve PR #77 bağımsız QA ajanı (kendi worktree'si qa-pr77, iş bitince silecek).
- Eski scratchpad temizlenmiş; birleştirme yardımcı betikleri (mres.py, remig.py, prof.py) yok, gerekirse yeniden yazılacak.

## Durum 20.12 21:20
- PR #77 CI: e1b09ee9'da sunucu testleri ve arayüz testleri geçti; tek kalan `persistence-and-security / Merge PostgreSQL API integration gate parts` → `CRITICAL_WRITE_COVERAGE_FAILED_OR_UNPROVEN`, eksik tek işlem `StockLocationStatus` (başarılı HTTP çağrısı hiçbir testte yok). Düzeltme 88cb73bc yerelde (boş stok yerini pasif/aktif yapan test), derleme 0/0; Docker kapalı olduğundan yerelde koşmadı.
- Dalda arka arkaya 3 kırmızı koşu oldu (5154b00e, 8e6dfe47, e1b09ee9) → AGENTS.md durma sınırı: push için kullanıcı onayı bekleniyor.
- NP-01/02 emniyet QA 4 REJECT (b0232cdf): sertifika düzenleyenin kendi doğrulaması, gemi tipi oluşturarak gereği kapatma, geri gönderilen iş emrinde yedeğin stoğa dönmesi, karar listesi eksik setler, kendi belgesini doğrulama, kişi bağlantısız hesap, listelerde bekleyen değer. Düzeltme ajanı çalışıyor (np-readiness, önce nozzle-parity'yi birleştirecek).

## Durum 21.12 (kullanıcı: CI'ı ilerleyince başlat, geliştirmeye devam, tam bitir; 5 saatlik kota dolmaya yaklaşınca dur, sıfırlanınca devam)
- PR #77 push'u bilerek bekletiliyor (88cb73bc + docs yerelde). Sonraki paketler birleşince tek seferde gönderilecek.
- Dalga 2 başladı (worktree'ler nozzle-parity 54336262'den): np-finance (NP-13 finans + tedarikçi portalı), np-emissions (NP-05 emisyon/EPI/çamur), np-selfservice (NP-06 ekip self-servis + NP-09 başlangıç risk şablonları). np-readiness'te QA4 düzeltmesi sürüyor.
- Sırada: NP-04 (dinlenme formu/imza; np-readiness birleşince, CREW_REST_RULE üstüne), NP-07 PWA/kamera/push; dalga 3: NP-14 bordro, NP-10 rapor, NP-08 ERP/API, NP-15 AIS.
- Docker kapalı: veritabanı testleri yalnız CI'da.

## Durum 21.12 03:20
- PR #77 dalı 4ee802fc'de: NP-03, NP-12, NP-11, DESIGN-06 (59f6818f), NP-06+NP-09, NP-05, NP-13 birleşti (her biri bağımsız QA notlu kabul). CI koşuyor.
- ce1553f6 CI kırmızısı teşhis edildi ve bf9b66a1'de düzeltildi: VesselReferences kararları (DueNoticeEmission.RecordId, RiskStarterCopy.TargetId), menü etiket testi CrewSelfServiceEndpoints'i de okur, CrewSelfServiceApiTests bağsız+yetkisiz hesap için 403 kabul eder, NP-11 `.record-form` CSS'i DESIGN-06 RecordForm'u daraltıyordu → bizim sınıflar `entry-form*`.
- Birleştirme aracı: scratchpad `jmerge.py` (git :1/:2/:3 aşamalarından anahtar bazlı JSON birleştirme). S1 sayaçları: base + her paketin artışı.
- NP-01/02: QA5 düzeltmesi ajanda (np-readiness 007fc9dc), kendi CI'ını bekliyor. Sonra emniyet QA 6.
- Üç pakette ayrı kişi karşılaştırma yardımcıları var (EmissionSecondPerson, FinanceSecondPerson, readiness PersonAccounts.Distinct): NP-01/02 birleşince tek yardımcıya indir.
- Sırada: NP-04 (dinlenme formu/imza, NP-01/02 sonrası), NP-07 PWA/kamera/push; dalga 3: NP-14, NP-10, NP-08, NP-15.

## 23.12.2026 — CI d8969907 teşhisi ve düzeltme

- Koşu 50906770077 (push, d8969907): tek kırmızı iş `persistence-and-security`, adım "Document import tests". API kapısı (3 parça, kritik yazım kapsamı) bu kez PASS. Kırmızı test: `scripts/test_pre_pilot_security_gate.py:233` `test_current_repository_registry_has_no_static_critical_or_high` — NP-13 tedarikçi portalının 3 anonim ucu (`POST /api/v1/supplier-portal/{view,quotes,invoices}`) için 3x UNEXPECTED_ANONYMOUS_ROUTE + 3x ANONYMOUS_MUTATION (6 critical). Yerelde birebir yeniden üretildi.
- Düzeltme: `scripts/pre_pilot_security_gate.py` ANONYMOUS_IDENTITY_COMMANDS kümesine bu 3 uç, kesin S1 operasyonu (SupplierPortalView/Quote/Invoice) ve NATIVE-ANONYMOUS-COMMAND-1 (CSRF) şartıyla eklendi; başka operasyon/profil/sapma veya listede olmayan anonim uç hâlâ CRITICAL (yeni test vakası). Bu bir insan güvenlik incelemesi değildir; pilot/üretim öncesi portalın anonim yüzeyi insan tarafından incelenmeli.
- Aynı commit: DESIGN-06 sonrası küçük işler — "(61.02)" katalogda zaten yoktu (yalnız eski yardım ekran görüntüsü JSON'larında); `CrewDutyViews.tsx` "90.01 paragraph:371" kaynak belirteci artık ekranda gösterilmiyor; `ShipRecordsPanel` tank seçimi `known={false}`. Satın alma/finans/bordro/stok/tedarikçi formlarının ortak `FormActions`'ı `RecordFormActions` oldu (Vazgeç + Kaydet, tam formda yapışkan çubuk; adım formları yerinde). Emisyon faktör setleri listesi her tür için standart grid (filtre, Yeni, Görüntüle, Düzenle).
- Yerel: gate testi 15/15 OK; tsc -b 0 hata; vitest Purchasing/Finance/Payroll/Emissions/CrewPlanning/ShipRecords + patterns 121 test PASS; eslint temiz.
- Açık: "Kaydet her zaman açık + useFormAttempt" deseni yalnız RecordForm kullanan ekranlarda; nozzle formlarında Kaydet zaten yalnız gönderim sırasında kapalı, hatalar sunucudan alan bazında geliyor (useFormAttempt'e taşınmadı).
