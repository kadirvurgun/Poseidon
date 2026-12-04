# SCREENS-CYBER: Siber envanter, kontrol, vaka ve hazırlık ekranları

Dal: `feature/screens-cyber`, taban `integration/full-screens-3-20261204` (a0f0f5ef). Durum: **AUTHORED_UNVERIFIED**. PostgreSQL testleri yazıldı, çalıştırılmadı (**DEFERRED**). Bağımsız QA ve CI yapılmadı.

Kaynak: 63.06 Rev3 (CYP-001..012, §18), 13.05 ekran sözleşmeleri `cyber-control`, `cyber-readiness`, `cyber-readiness-dashboard`, `cyber-incident`. Eksik listesi: `docs/phases/SCREENS-READONLY-B.md`, `SCREENS-COMMAND.md`.

## Çalışan davranış (kodda; gerçek PostgreSQL üzerinde doğrulanmadı)

1. **IT/OT envanteri.** Gemi ve şirket için ayrı listeler. Gemi sistemi mevcut ekipman kaydına bağlanabilir. Ekipmanı okuyamayan kişi bağlantıyı göremez, ekleyemez ve kaldıramaz. Her kayıt yeni bir sürümdür.
2. **Siber kontrol.** Taslak, inceleme, onay/iade/ret, yeni taslak ve kullanımdan kaldırma. Kanıt, mevcut kanıt kaydının o anki sürümüne bağlanır; kanıt sonradan değişirse onay `evidence_changed` ile durur. "Uygulandı" ve "etki saptanmadı" kanıt ister. Kontrolün **herhangi bir** sürümünü yazan, düzenleyen veya gönderen kişi karar veremez. Bunu uygulama ve veritabanı tetikleyicisi ayrı ayrı reddeder.
3. **Siber vaka.** En çok bir adı açık emniyet olayına bağlanır; bağlantı değişmez. Değerlendirmeyi, vakanın hiçbir sürümünü yazmamış bir insan yapar. Düzeltme değerlendirmeyi geri alır. Sınırlandırma yalnız öneridir: başka bir kişi iade veya reddeder, hiçbir sisteme bir şey gönderilmez.
4. **Hazırlık ekranları.** Gemi başına sonuç yalnız FAIL veya UNKNOWN. PASS tipi, puan ve yüzde yoktur. Kaydı olmayan gemi ve okunamayan kaynak UNKNOWN kalır; nedenler tek tek yazılır.

**Gizli bildirimler.** Vaka bağlantısı, seçenekler, `cyber_events` ve `cyber_actions` yalnız adı açık (NAMED) olayları okur. Bu iki bölüm daha önce gizli bildirimleri de listeleyip sayıyordu; düzeltildi. Gizli bir olayı bağlama denemesi, olmayan olayla aynı yanıtı alır.

**İnsan kararı.** Kontrolün gönderilmesi, incelenmesi, yeniden açılması ve kullanımdan kaldırılması, vakanın değerlendirilmesi, sınırlandırma önerisi ve kararı tam olarak bir `Human` üyelik ister (`CertificateRenewalEndpoints.Human`, MoC ve varış kararıyla aynı yardımcı). AI ve Service hesabı aynı yetkilerle yalnız taslak ve vaka bildirimi yazabilir. Test: `Cyber_reviews_decisions_and_submissions_need_exactly_one_human_membership`.

**Okuyana göre sonuç.** Hazırlık sonucu saklanmaz; her okumada okuyanın kendi yetkileriyle hesaplanır. Yetkisi olmayan kaynak yalnız "okuyamazsınız" nedeni olarak görünür. Bağlı kanıt sayısı verilmez. Gizli olaylar hiçbir kayda, sayıya veya sonuca katılmaz. Test: `Readiness_is_computed_with_the_rights_of_each_reader_and_ignores_confidential_reports`.

**Saklanmayanlar.** Parola/anahtar, ağ adresi/port ve saldırı ayrıntısı içeren metin 422 ile reddedilir; reddedilen metin yanıta ve denetim kaydına yazılmaz. Şemada IP, seri numarası veya kimlik bilgisi sütunu yoktur. Denetim desen eşleşmesidir: serbest metinde her gizli bilgiyi yakalayacağı garanti edilemez.

### Sunucunun kapalı tuttuğu adımlar

| Adım | Ret kodu | Eksik kaynak |
|---|---|---|
| Vakayı kapatma | `closure_sources_missing` | Etki ve geri yükleme doğrulaması, izleme planı, kişisel veri kararı, saklama kuralı |
| Sınırlandırmayı onaylama | `operational_authorization_missing`, `containment_runbook_missing` | OT için operasyonel yetkilendirme (60.01), yayımlanmış prosedür |
| "Sınırlandırma gerekmez" kararı | `containment_runbook_missing` | Yayımlanmış prosedür |
| UNASSESSED dışında önem derecesi | `severity_policy_missing` | Yayımlanmış önem ölçeği |
| Kontrolü gerekli kontrol olarak yayımlama | uç yok | Gerekli kontrol kümesi, kurtarma hedefi, geri yükleme testi |

## Yeni uçlar

Yazmalar CSRF, Idempotency-Key ve beklenen sürüm ister. Profil: GET NATIVE-READ-1, POST NATIVE-COMMAND-1. İlk iki satır dışındakiler `/api/v1/vessels/{vessel}` altındadır.

| Uç | Yetki |
|---|---|
| GET `/api/v1/cyber-company-assets`, `/{id}` | cyber.asset.read + kiracı genelinde okuma veya yönetim |
| POST `/api/v1/cyber-company-assets`, `/{id}/state` | cyber.asset.write + kiracı genelinde yönetim |
| GET `cyber-assets`, `cyber-assets/{id}` | cyber.asset.read |
| POST `cyber-assets`, `cyber-assets/{id}/state` | cyber.asset.write + gemi düzenleme |
| GET `cyber-controls`, `cyber-controls/{id}` | cyber.control.read + cyber.asset.read |
| POST `cyber-controls`, `cyber-controls/{id}/state` | cyber.control.write + gemi düzenleme |
| POST `cyber-controls/{id}/review` | cyber.control.approve, tek insan üyeliği |
| GET `cyber-incidents`, `cyber-incidents/{id}` | cyber.incident.read + cyber.asset.read |
| POST `cyber-incidents`, `cyber-incidents/{id}/containment` | cyber.incident.write + gemi düzenleme |
| POST `cyber-incidents/{id}/decision`, `…/containment/{proposal}/review` | cyber.incident.decide, tek insan üyeliği |

Hazırlık ekranları ayrı uç kullanmaz; mevcut `command-dashboards/{screen}` ucunu ve `cyber.readiness.read` yetkisini kullanır. Dokuz yeni yetki hiçbir rol paketinde değildir; ayrıca verilmelidir.

Migration: `20261204084214_CyberRecords` (`cyber` şemasında beş tablo; değişmezlik ve görev ayrılığı tetikleyicileri). Sentetik örnekler yalnız taslaktır (`CyberRecordFixtures`).

## S1 sözleşmesi: her yazma için başarılı (2xx) HTTP testi

`contracts/security/s1-current-scope.v1.json` on bir girdi aldı (352/342/367). Testler `DirectoryWorkspaceTests` sunucusunda, `CyberRecordTests.cs` dosyasındadır; `Accepted(...)` çağrıları 200 bekler.

| operationId | Başarılı HTTP testi |
|---|---|
| CyberAssetSave | `Cyber_inventory_links_equipment_keeps_history_and_refuses_secrets_and_network_addresses` |
| CyberAssetState | aynı test (RETIRE) |
| CyberCompanyAssetSave | `Company_systems_need_tenant_wide_rights_and_never_appear_in_a_vessel_list` |
| CyberCompanyAssetState | aynı test (RETIRE) |
| CyberControlSave | `Control_review_is_refused_to_every_author_of_any_version_and_approval_is_not_a_pass` |
| CyberControlState | aynı test (SUBMIT, REVISE) |
| CyberControlReview | aynı test (APPROVE) |
| CyberIncidentSave | `Cyber_case_links_one_named_event_is_triaged_by_another_person_and_cannot_be_closed` |
| CyberIncidentDecision | aynı test (TRIAGE) |
| CyberContainmentPropose | aynı test |
| CyberContainmentReview | aynı test (RETURN) |

Hiçbir zaman başarılı olamayacak bir işlem eklenmedi: kapalı adımlar ayrı işlem değildir, başarılı olabilen işlemin içinde reddedilen kararlardır. `CyberRecordAuditContractTests` satırların kaydedicinin önce/sonra kuralını geçtiğini veritabanı olmadan sınar. Gerçek gözlem CI'da oluşacaktır.

## Kaynaktan sapmalar

- Envanterde inceleme/yayım yaşam döngüsü ve 59.04 kurulum/sahip sürüm bağları yok. Bölge (zone) yalnız beyan edilen bir addır, incelenmiş bölge kaydı değildir.
- Gereklilik (60.03) bağları yok.
- Kontrol metinleri en çok 2000 karakter (kaynak 4000), çünkü istek gövdesi 16 KB ile sınırlıdır. Vakanın ilk gözlemi 4000 karakterdir.
- Vaka kaydı yalnız UNASSESSED önemle değerlendirilir; kapatma, yeniden açma, izleme ve geri yükleme durumları saklanamaz.

## Doğrulama

04.12.2026, yerel, Docker olmadan:

| Kontrol | Sonuç |
|---|---|
| Release derleme (`Poseidon.slnx`) | Hata ve uyarı yok |
| `has-pending-model-changes` | Değişiklik yok |
| Domain.Tests (Integration dışı) | 1853/1853 |
| Persistence.Tests (Integration dışı) | 213/213 |
| Api.Tests (Integration dışı) | 577/577 |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_pre_pilot_security_gate`, `test_i18n_untranslated` | OK |
| TypeScript typecheck, eslint (`src/product`, `src/help`) | Temiz |
| Etkilenen vitest dosyaları (47 dosya) | 1473/1473 |

Vitest ilk çalıştırmada 1471/1473 idi: bir kılavuz bağlantısı geçersizdi (düzeltildi) ve `HelpPanel.test.tsx` içindeki bir test, aynı anda .NET derlemesi çalışırken 5 saniyelik süreyi aştı. O test değiştirilmedi; ikinci çalıştırmada geçti.

DEFERRED:

- `CyberRecordTests` ve güncellenen diğer PostgreSQL testleri (`Category=Integration`).
- Migration'ın ve tetikleyicilerin gerçek veritabanında uygulanması; EF sorgularının PostgreSQL'de çalışması.
- S1 kaydedicisinin on bir işlemi gerçekten gözlemesi (CI).
- Tam vitest paketi ve Playwright.

## Yapılmayanlar

- Kurtarma hedefi, geri yükleme testi ve erişim gözden geçirme kayıtları yok; hazırlık bu yüzden UNKNOWN'dan iyi olamaz.
- Sınırlandırma taleplerinin hesap, yetki, yapay zekâ veya iş emri modüllerine iletilmesi yok.
- Otomatik tarama, sistem keşfi ve çevrimdışı yazma yok.
- Ekran çevirileri ve kılavuzlar dil uzmanı tarafından incelenmedi (`reviewed: false`).
- OpenAPI, `api.d.ts` ve rota anlık görüntüsü üretilmedi (koordinatör). Bu dosyalara bağlı kontroller o zamana kadar yeşil sayılmaz.
