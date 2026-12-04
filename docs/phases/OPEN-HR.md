# OPEN-HR: personel alanında kapalı kalan adımlar

Dal: `feature/open-hr`, taban `85de62c9`. Durum: **AUTHORED_UNVERIFIED**. Docker istemeyen testler geçti. PostgreSQL testleri yazıldı, yerelde çalıştırılmadı (DEFERRED). Bağımsız QA ve CI yapılmadı.

Kaynak: 52.01 Rev6. Kullanıcı kararı (04.12.2026): eksik kural yüzünden kapalı kalan adım yazılır; kural, şirketin girdiği, sürümlü ve başka bir insanın onayladığı **ayar** olur. Ayarlar şirkete aittir, uzman onayı veya yasaya uygunluk kanıtı sayılmaz.

## Artık uçtan uca yapılabilenler

| Bölüm | Adımlar | Migration |
|---|---|---|
| İzin hakkı | Ayarlar > İzin hakkı → ikinci kişi onaylar → açılış bakiyesi → İzin hakkını hesapla → ikinci kişi onaylar. Kayıt, kural sürümünü ve günlerini gösterir. | `HrLeaveEntitlement` |
| Sözleşme dosyası | Taslağa PDF/JPEG/PNG ekle → virüs taraması → yetkili kişi açar | `HrContractDocuments` |
| Vardiya | Haftalık düzen, mola, Ayarlar > Çalışma süresi, hesap bağı, kendi vardiyası ve yanıtı, değişim, gelmeme/geç kalma, CSV aktarımı, doğrulanmış kaydın düzeltmesi, dönem kapatma/açma, süre ve fazla mesai (yalnız saat) | `HrShiftFollowUp` |
| Şirket içi yer değişikliği | İstihdam > Departman, görev ve yönetici > Değişiklik planla → gönder → ikinci kişi onaylar. Önceki yer bir gün önce kapanır. Şirket sayfası güncel listeyi gösterir. | `HrPlacementChecklist` |
| Ayrılış ve geçiş | Ayarlar > kontrol listesi → onay → planda listeyi başlat → maddeleri tamamla → Uygula. Plan; sorumlusuz kalan departmanı, yöneticisiz kalan kişiyi ve hesap bağını listeler. | `HrPlacementChecklist` |
| Biten sözleşmeler | Sözleşmeler sayfasında "İşlem gerektiren sözleşmeler", kişi sayfasında sayı. Süreyi sözleşme türündeki bildirim günü belirler. | yok |

Ayar yoksa ekran ne eksik olduğunu yazar ve Ayarlar'a bağlar. Kontrol listesi ayarı olmayan şirkette adım engellenmez ve "tamamlandı" da denmez.

## Önce girilecekler

1. Şirket etkin ve işveren rolü tam, kişi doğrulanmış, istihdam onaylı.
2. Departman onaylı (yer değişikliği için); bakiyeli izin türü onaylı (izin hakkı için); sözleşme türünde bildirim günü (uyarı için).
3. Ayarlar: `LeaveEntitlement`, `WorkTime`, `TransitionChecklist` (kullanım: Exit, Transfer veya Placement). `--demo-fixtures` komutu her biri için açıkça **FICTIONAL** bir taslak yazar; onayı ikinci hesap verir.
4. İki ayrı insan hesabı: biri hep yazar, öteki hep onaylar. Bir ayarın eski veya iptal edilmiş sürümünü yazan da yenisini onaylayamaz. Geçişte üç hesap gerekir.

## Yeni yetkiler

`hr.rule.read`, `hr.rule.write`, `hr.rule.approve`, `hr.contract.document.read`, `hr.shift.self`, `hr.person.account.write`, `hr.person.account.approve`. Yer değişikliği ve kontrol listesi `hr.employment.*` (geçişte ayrıca `hr.transfer.*`) yetkilerini kullanır.

## Yeni uçlar (`/api/v1/hr`)

- `rule-sets` (GET, POST), `rule-sets/{id}` (PUT), `/status`, `/decision`; `leave-accruals` (POST)
- `contracts/{id}/files` (GET, POST), `files/{file}/bytes` (PUT, GET), `files/{file}/access` (POST)
- `my-shifts` (GET), `my-shifts/{id}/acknowledgement`, `my-shifts/attendance/{id}/statement`, `my-shifts/cases`, `my-shifts/cases/{id}/response`
- `shift-rosters/{id}/cases` (GET), `shift-rosters/{id}/attendance-import`, `shift-cases`, `shift-cases/{id}/decision`
- `person-accounts` (GET, POST), `/{id}/status`, `/{id}/decision`
- `placements` (GET, POST), `placements/{id}` (PUT), `/status`, `/decision`
- `checklists` (GET, POST), `checklists/{id}/steps`; `contract-attention` (GET)

OpenAPI ve `api.d.ts` bu dalda üretilmedi; birleştirmede üretilir. S1 sayıları: 421→445 rota, 409→432 kritik rota, 434→457 kritik işlem.

## Bilerek yapılmayanlar

- **Ücret, banka, bordro, ödeme, prim, vergi ve parasal personel maliyeti:** 52.01 paragraph:7 açıkça kapsam dışı bırakır; ayrıca 52.01 paragraph:460, 928, 3474; 04.01 paragraph:88; 59.01 paragraph:1625; 63.04 paragraph:65; 54.01 paragraph:245. Alan, ekran, uç, rapor veya dışa aktarma yoktur. Fazla mesai yalnız saattir ve CSV'de para yoktur.
- **İşe alım kampanyası, elektronik sözleşme imzası, tıbbi tanı, SGK/vergi bildirimi:** 52.01 paragraph:7.
- **Kimlik belgesi ve sağlık uygunluğu:** sahibi 53.01 ve 58.04 ekranlarıdır; ikinci depo kurulmadı.
- **Yasal izin, ihbar ve tazminat hesabı:** yasal kural kaynakta verilmez. Yalnız şirket ayarı uygulanır.

## Kalanlar

- Onaylı departmanı taşıma veya yeniden adlandırma (organizasyon değişiklik seti) yok; yeni departman açılıp eskisi kapatılır.
- Biten sözleşme uyarısı ekrandadır. E-posta veya bildirim merkezi gönderimi yoktur; o altyapı bu paketin dışındadır.
- Kontrol listesi erişimi kendisi kapatmaz. Hesap ve rol, Kullanıcılar ve yetkiler sayfasında kapatılır.
- Yer değişikliği ikinci bir sözleşme sürümü üretmez; sözleşme gerekiyorsa ayrıca düzeltilir.

## Kontroller

| Kontrol | Sonuç |
|---|---|
| Release derleme (Domain, Persistence, Api testleri) | geçti |
| Domain | 2043 geçti, 0 başarısız |
| Persistence, Docker istemeyen | 252 geçti, 0 başarısız |
| Api, Docker istemeyen | 633 geçti, 0 başarısız |
| EF bekleyen model değişikliği | yok |
| Vitest (Hr*, People, CrewAssignments, help, i18n), tsc, eslint | 1177 test geçti; tsc ve eslint temiz |
| `test_critical_write_coverage`, `test_i18n_untranslated` | 35 test geçti |
| PostgreSQL entegrasyon testleri, Playwright, bağımsız QA, CI | DEFERRED |

Son kapıda bulunan hata: 40 yeni HR ret kodu `SecurityEventCodes` listesinde yoktu. Bu kodlar gerçek sunucuda 409/422 yerine denetim hatası üretirdi. Kodların tümü eklendi.
