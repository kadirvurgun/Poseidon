# PRODUCT-UX-13 — OFF-05 iş izni çevrimdışı taslak kuyruğu (RAD-001-AC2)

Durum: **AUTHORED + yerel hedefli testler geçti**. PG entegrasyon testleri yazıldı ama koşulmadı, **DEFERRED** (Docker yok); sunucu tarafı replay yolları bu yüzden henüz doğrulanmadı. Bağımsız QA 13.12 13:45'te başladı. Push yok (kimlik dalı CI kırmızı).
Kaynak: `docs/requirements/po-rad-20261210.md` RAD-001-AC2; plan `docs/analysis/rad-001-002-gap-20261213.md` OFF-05.
Commit'ler: b36bf477 (backend, migration `20261213100633_PermitToWorkOffline`), aaaec977 (UI); alt-ajan, birleştirme 9d56bffa.

## Teslim edilenler
- **Uçlar** `/api/v1/permit-to-work-offline?vesselId=` altında; gemi başına tek kayıt (enrollment) var:
  - kayıt listesi ve kayıt,
  - yenile, anahtar, iptal, kayıp, temizle, replay,
  - geçmiş ve çakışma.
  - Hepsi endpoint profili, S1 kapsamı ve denetim sözlüğüne kayıtlı.
- **Çevrimdışı izin verilenler:** taslak oluşturma ve düzenleme, gaz ölçümü, planlı izolasyon noktası.
  - Gaz ve izolasyon kayıtları `CapturedOffline` bayrağıyla "çevrimdışı yakalandı, doğrulanmadı" olarak saklanır.
  - Bu kayıtlar onay kontrol listesinde kanıt sayılmaz. Limit dışı bir ölçüm yalnız engel olabilir.
- **Asla çevrimdışı yapılamayanlar:** gönderme, onay, imza, aktivasyon, uzatma, kapama ve izolasyon uygula/doğrula/kaldır.
  - Replay izin durumunu değiştirmez; her replay sonrası bir koruma bunu denetler.
- **Sunucuda yeniden denetlenenler:** kiracı, gemi, güncel PTW yazma yetkisi (403 `offline_authority_withdrawn`), insan aktör, politika ve kira penceresi (409 `offline_capture_outside_lease`).
- **İdempotens:** aynı komut tek etki üretir. Aynı kimlik farklı içerikle gelirse 409 `offline_command_reused` döner.
- **Zincirli yakalama:** aynı izin üzerindeki ardışık yakalamalar öncekine bağlanır. Önceki kaydedilene kadar 409 `offline_predecessor_pending` döner.
- **Çakışma:** sunucu taslağı değişmişse sonuç `MaterialConflict` olur ve çakışma merkezinde (`permitToWork`) görünür. Ancak gerekçeli açık insan seçimiyle (sunucuyu tut / kendi kopyamı kullan) çözülür; son yazan kazanmaz.
- **Değiştirilemezlik:** sonuç ve yaşam döngüsü tabloları tetikleyiciyle değiştirilemez, kayıtlar silinemez.
- **UI:** `PermitToWorkWorkspace` içinde çevrimdışı panel var.
  - Panel şifreli kuyruğu, `OfflineSyncStrip` şeridini, reddedilen kayıtları ve çakışma kararını gösterir.
  - Çevrimdışıyken taslak cihaz kuyruğuna kaydedilir.
  - İş akışı düğmeleri gerekçesiyle kapalıdır.
  - Çevrimdışı gaz ve izolasyon satırlarında "Çevrimdışı yakalandı · doğrulanmadı" rozeti bulunur; rozet hiçbir zaman yeşil değildir.
  - Metinler 17 dilde.

## Bilinen sınırlar ve insan kararı bekleyenler
- **İş kuralı reddi:** iş kuralı reddi (ör. yinelenen izin no, onaylı listede olmayan iş türü) kaydı "reddedildi" yapmaz. Senkron durur, taslak kullanıcı müdahalesine kadar kuyrukta kalır.
- **Çevrimdışı yenileme:** çevrimdışında sayfa yenilenirse kuyruk ancak bir sonraki çevrimiçi hazırlıkta yeniden görünür. Bu §7.3 kararına kadar kapalı başarısızlık davranışıdır.
- **Doğrulama yetkisi:** çevrimdışı gaz ve izolasyon kaydını bağlantı dönüşünde kimin doğrulayacağı belli değil. Bu §7.6 Marine SME kararıdır.
- **Test kapsamı:** "yenilemeden sonra kuyrukta" UI testleri cihaz deposunun yerine geçen bir sahte kullanır. Gerçek IndexedDB yalnız ortak depo testleriyle kapsanıyor.

## Doğrulama (birleşik dal 9d56bffa, gerçek)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 hata / 0 uyarı |
| Domain (tam) | 2697/2697 |
| API (Integration dışı) | 771/771 |
| Persistence `Category=Unit` | 213/213 |
| Persistence `ApiSecurityAuditLiteralCode` + `MigrationIdOrdering` | 12/12 |
| `has-pending-model-changes` | değişiklik yok |
| `test_endpoint_profiles` + `test_s1_audit_contract` | OK |
| OpenAPI (950 yol) + `api.d.ts` yeniden üretimi | farksız |
| `tsc -b` | 0 |
| `eslint .` | 0 |
| i18n | 0 eksik / fazla |
| vitest (alt-ajan) PTW/offline/çakışma merkezi/sync/tug/i18n/tema | 424/424 |
| vitest (alt-ajan) denetim | 90/90 |
| PG `PermitToWorkOfflineApiTests` | **DEFERRED** |
| Playwright | **DEFERRED** (OFF-10) |

## Bağımsız QA (13.12, alt-ajan, yazar ≠ inceleyici, HEAD 9d56bffa)
Durum yükseltme yolu bulunmadı. Kontrol edilen ve sorunsuz çıkanlar:
- yalnız 4 çevrimdışı işlem kabul ediliyor,
- replay sonrası durum koruması var,
- yeniden doğrulama sırası doğru,
- idempotens ve SERIALIZABLE/`PostgresFailure` sınıflandırması doğru,
- iş yollarında ham SQL yok.

QA'nın koştuğu testler: Domain 49/49, Persistence 4/4, API 3/3, vitest 35/35.

| # | Bulgu | Durum |
|---|---|---|
| 1 | **Major, emniyet:** çevrimdışı limit dışı gaz ölçümünü, ondan sonra yapılan çevrimdışı normal bir okuma gizliyor. Kapı açılıyor ve çevrimiçi yeniden ölçüm yapılmadan onay verilebiliyor. | Düzeltme alt-ajanda (13.12 14:00) |
| 2 | **Major:** cihaz kuyruğu iş kuralı kaynaklı 4xx hatalarında sonsuza kadar tıkanıyor. Kayıt silinemiyor; zincirdeki sonraki kayıt öncekini sonsuza dek bekliyor. | Düzeltme alt-ajanda |
| 3 | **Major:** çakışma görünümü tehlike, kontrol, ekip, risk ve ekipman alanlarını göstermiyor. "Kendi kopyamı uygula" seçilirse çevrimiçi eklenen tehlike sessizce siliniyor. | Düzeltme alt-ajanda |
| 4 | **Minor:** savunma amaçlı istisnalar denetim kaydı olmadan 500 dönüyor. | Düzeltme alt-ajanda |
| 5 | **Minor:** gaz ve izolasyon satırında durum metni yanlış ("hâlâ taslak"). | Düzeltme alt-ajanda |
| 6 | **Minor:** zincirli yakalamada çakışmanın "önce" değeri eski. | Düzeltme alt-ajanda |
| 7 | **Test boşlukları:** iptal/kayıp sonrası replay, gemi dışı kimlik, eşzamanlı replay, `useCaptured`, uçtan uca gaz engeli. | Düzeltme alt-ajanda (PG testleri yazılacak, DEFERRED) |

OFF-06 alt-ajanına aynı kusurları risk dikeyine taşımaması için uyarı gönderildi.
