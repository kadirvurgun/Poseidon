# SCREENS-PARAMETERS — Parametreler ve sistem tanımları

Durum: `AUTHORED_UNVERIFIED`. Hiçbir test, derleme, typecheck veya tarayıcı yolculuğu çalıştırılmadı (DEFERRED).
Kaynak: 54.01 Rev4 §6 (CFG-S01..S07) ve §7 durum makinesi; 13.05 modül 24 `tenant-configuration`. Dayanak backend: PLAN-1511-5401 (CFG3).

## Açılan ekranlar (`/app/tenant-configuration`, yetki `config.read` + tenant geneli okuma)

| Ekran | Rota | Yapılan |
|---|---|---|
| CFG-S01 | kök rota (`?q&owner&risk&kind&status&offset`) | 354 tanımın tamamı: sahibi, kaynak belge, tür, risk, kapsam, durum, etkin değer ve kaynağı |
| CFG-S01/S02 | `/definitions/{key}` | Tanım bilgisi, kaynaktaki yeri, etkin değer çözümü (güncel ve geçmiş an), kayıtlı değerler |
| CFG-S02 | `/new/{key}` | Tipli değer, kapsam, seçici, geçerlilik (UTC + yerel saat dilimi), gerekçe; göndermeden önce karşılaştırma |
| CFG-S03 | `/changes`, `/changes/{id}` | Bekleyen öneriler, eski/yeni değer, onay/ret. Öneren kendi önerisine karar veremez (sunucu kuralı) |
| CFG-S04 | `/schedule` | Başlangıcı ileride olan onaylı seçimler |
| CFG-S05 | `/changes/{id}` | Değişmez tarihçe: kayıt zamanı ile geçerlilik ayrı, karar, SHA-256; eski değer yalnız yeni öneri olarak açılır |
| CFG-S06 | `/registry` | Sahibi olan belgeye göre tanım ve uygulanmış sayıları; salt okunur |
| CFG-S07 | `/consumers` | Yalnız kayıt gerçeği: sahip denetimi kayıtlı mı. Son temas "Bilinmiyor" |

Uygulanmamış tanımlar kaynak belgesiyle listelenir, "Henüz uygulanmadı" yazar ve düzenlenemez. `account.invite_hours` kendi sayfasına (`/app/user-admin`) bağlanır.
Kaynakta iki `control.*` satırı belge yerine işlev adı yazar; bunların belgesi "Kaynakta belirtilmemiş" görünür.

## Backend

- `GET /api/v1/parameter-inventory` (`ListParameterInventory`, NATIVE-READ-1, `config.read`)
- `GET /api/v1/parameter-changes` (`ListParameterChanges`, NATIVE-READ-1, `config.read`)
- `contracts/parameters.v1.json` envanter satırları `scripts/parameter_inventory.py` ile kaynaktan genişletildi ve API'ye gömüldü.
- Yazma uçları değişmedi. Migration, yeni yetki ve yeni denetim kodu yok.

## Backend'i olmadığı için yapılmayanlar

- DRAFT/VALIDATED ayrımı, taslak kaydetme, düzeltmeye geri gönderme; öneri doğrudan IN_REVIEW olur.
- Etki analizi (etkilenen kayıt, açık iş, çakışma), simülasyon, çoklu onay (quorum).
- Etkinleştirme, takvim iptali, bağımlılık hazırlığı, epoch. Onaylanan değer `APPROVED_NOT_ACTIVATED` kalır ve olumlu kullanım vermez.
- Tüketici sürümü, gecikme, heartbeat, yeniden deneme; hiçbir sahip adaptörü kayıtlı değil.
- Öneren ve karar verenin adı (yalnız kimlik başlangıcı gösterilir).
- Kaynaktaki 354 tanımın 12'si kayıtlı; kalan 342'sinin ürün işlevi yok (biri kendi sayfasında yönetilir).

## Yazılan testler (DEFERRED)

- `frontend/src/product/ParameterWorkspace.test.tsx`: 13 test (sözleşme, rota, süzme, düzenlenemezlik, öneri, idempotency, karar ayrımı, tarihçe, takvim/kullanım dürüstlüğü, yetkisiz).
- `tests/Poseidon.Api.Tests/ParameterApiTests.cs`: envanter ve değişiklik listesi için 2 PostgreSQL testi.
- `tests/Poseidon.Domain.Tests/ParameterRegistryTests.cs`: envanterin yeni alanları.

## Entegrasyonda yapılacaklar

OpenAPI dışa aktarımı, `api.d.ts`, rota anlık görüntüsü ve S1 sayıları yeniden üretilecek. 17 dil kataloğu dolduruldu; TR/EN dışındaki 14 dil makine taslağıdır, insan incelemesi yoktur. Kılavuzlar TR/EN, `reviewed: false`, ekran görüntüsü yok.
