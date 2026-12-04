# SCREENS-CARGO: Yük dosyaları ve tehlikeli yük ekranları

Dal: `feature/screens-cargo`, taban 68f47a40. Durum: **AUTHORED_UNVERIFIED**. PostgreSQL testleri yazıldı, çalıştırılmadı (**DEFERRED**). Bağımsız QA ve CI yapılmadı.

Kaynak: 62.03 (yük kayıtları), 61.02 §17 (tehlikeli yük müdahalesi), 54.02 ve 13.02/13.05 ekran sözleşmeleri `cargo-applicability`, `imdg-control`, `bulk-cargo-readiness`, `dangerous-goods-response`.

## Çalışan davranış (kodda; gerçek PostgreSQL üzerinde doğrulanmadı)

1. **`cargo-applicability`.** Geminin bütün yük dosyaları. Yeni dosya, taslak düzenleme, gönderme, düzeltme, kapatma, yeniden açma, geri çekme isteği ve kararı. Hangi kuralın geçerli olduğu `UNRESOLVED` kalır.
2. **`imdg-control`.** Paketli ve biçimi bilinmeyen dosyalar. Beyan, belge, yük birimi, gemide görülenler ve bağımsız incelemeler.
3. **`bulk-cargo-readiness`.** Katı dökme ve biçimi bilinmeyen dosyalar. Numune, laboratuvar, nem, TML, tahıl izni, stabilite ve yükleme planı belgeleri. Değerler hiçbir sınırla karşılaştırılmaz.
4. **`dangerous-goods-response`.** Salt okunur. Açık dosyalardaki EmS, MFAG, SDS ve müdahale planı **referansları** ile geminin belgeleri. Tavsiye üretmez, insan koordinasyonu notu her zaman görünür.

Dosya sonucu saklanmaz, her okumada hesaplanır ve yalnız `NOT_READY` veya `UNKNOWN` olur. Hazır, doğrulanmış, geçti ve uygulanmaz değerleri veritabanı CHECK kısıtlarında da yoktur. Boş bırakılan alan bilinmiyor kalır; sıfır yazılmaz.

Dosyanın herhangi bir sürümünü yazan veya gönderen kişi hiçbir incelemeyi ve geri çekme kararını veremez; gözlem ekleyen kişi gözlem inceleyemez. Kararlar tam olarak bir `Human` üyelik ister. Kural komutta, ekran bayraklarında ve veritabanı tetikleyicisinde uygulanır.

Görülmeyen bölüm boş değil "yetkiniz yok" olarak yazılır. Sefer bağlantısı `operations.voyage.read`, belge bağlantısı `file.read` ister. Dosyada göremediği bağlantı olan kişi dosyayı düzenleyemez (409), böylece kayıtlı bağlantı sessizce silinmez.

### Kaynağı olmadığı için kapalı adımlar

| Adım | Ret kodu | Eksik kaynak |
|---|---|---|
| Sınıflandırmayı doğrulama (VERIFIED) | 422 `classification_source_unavailable` | IMDG/IMSBC içeriği, uzman onayı |
| Gözlemi geçti sayma (PASS) | 422 `control_rule_unavailable` | Onaylı yük kural seti, ayrım tablosu, personel ve donanım kuralları |
| Uygulanmaz sayma (NOT_APPLICABLE) | 422 `applicability_source_unavailable` | Onaylı uygulanabilirlik kuralları |
| Manifesto servisinden veri alma | uç yok | Manifesto servisi |
| EmS ve MFAG metni, onaylı müdahale planı | uç yok | Kod içeriği ve onaylı plan |

## Yeni uçlar (`/api/v1/vessels/{vessel}` altında)

| Uç | Yetki |
|---|---|
| GET `cargo-cases`, `cargo-cases/{id}` | cargo.case.read (ayrıntı: cargo.detail.read; sefer ve birimler: cargo.logistics.read) |
| POST `cargo-cases`, `cargo-cases/{id}/state` | cargo.case.write + üç okuma yetkisi + gemi düzenleme |
| POST `cargo-cases/{id}/observations` | cargo.observation.record |
| POST `cargo-cases/{id}/classification-review` | cargo.classification.verify, tek insan üyeliği |
| POST `cargo-cases/{id}/observations/{observation}/review` | cargo.observation.review, tek insan üyeliği |
| POST `cargo-cases/{id}/retraction-review` | cargo.retraction.verify, tek insan üyeliği |
| GET `dangerous-goods-response` | emergency.dangerous_goods_response.read + cargo.case.read |

Dokuz yeni yetki hiçbir rol paketinde değildir; ayrıca verilmelidir.

Migration: `20261204115246_CargoRecords` (`cargo` şeması, dört tablo, değişmezlik ve görev ayrılığı tetikleyicileri). Sentetik örnek: gemi başına bir eksik taslak (`CargoRecordFixtures`, isteğe bağlı).

S1 sözleşmesi altı yazma girdisi aldı: 403 route / 392 kritik route / 417 kritik işlem. Her yazma için başarılı HTTP çağrısı `CargoRecordTests.cs` içindedir ve PostgreSQL ister (**DEFERRED**).

## Gerçekten çalıştırılan kontroller

| Kontrol | Sonuç |
|---|---|
| Release derleme: üç .NET test projesi ve DbMigrator (API'yi de derler) | 0 hata, 0 uyarı |
| `dotnet ef migrations has-pending-model-changes` (PoseidonDbContext) | Bekleyen değişiklik yok |
| Docker gerektirmeyen testler (`Category=Integration` hariç) | Domain 1984, Persistence 231, Api 627: hepsi geçti. Domain ve Persistence ilk koşuda birer testte kaldı (ekran sayısı, beklenen hata metni); testler düzeltilip ikisi yeniden koşturuldu |
| Frontend `tsc -b`, `eslint .` | Hata yok |
| Frontend vitest, tam koşu | 3551 testten 3540 geçti, 11 kaldı: 9'u `offline-shell-build` (yerel Node 22), 2'si `DefectWorkspace` ve `DowntimeWorkspace` zaman aşımı |
| Tekrar: bu iki dosya, yardım testleri ve `CargoRecordsPanel` (13 test) | 1035 test geçti |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated` | Geçti |
| `secret_scan.py --mode repository` | Çıkış kodu 1: depoda önceden bulunan bulgular. Bu dalda değişen hiçbir dosya listede değil |

## Çalıştırılmayanlar (DEFERRED)

- `CargoRecordTests` (6 PostgreSQL testi), migration'ın gerçek veritabanında uygulanması, tetikleyiciler.
- Playwright, tarayıcıda görsel kontrol, bağımsız QA, CI.
- 15 dildeki çeviriler ana dil konuşanı tarafından okunmadı. Kılavuzlar yalnız TR ve EN'dir, `reviewed: false`.

## Kaynaktan sapmalar

- Ayrı "yeniden değerlendir" ucu yok; sonuç her okumada hesaplanır.
- Yük zabiti bir görev metnidir, personel kaydına bağlanmaz.
- Kanıtlar ayrı liste değil, amaçlı tek belge listesidir.
- Gönderilen her sürüm için bir sınıflandırma incelemesi vardır. Olumsuz gözlem, düzeltmesi incelenene kadar sayılır.
- Bağlı sefer sürerken dosya kapatılamaz (`cargo_operation_active`).
- Ekranlar çevrimdışı çalışmaz.
- Gemi tipi ekranlarındaki yük bölümleri ve varış ekranındaki `CARGO_CONTEXT_UNAVAILABLE` açık noktası değişmedi; yük dosyaları onlara bağlanmadı.
- `HrForm` bileşenine form alanlarının altında içerik gösteren isteğe bağlı `after` alanı eklendi.

## Birleştirme notu

OpenAPI dışa aktarımı, `api.d.ts` ve route snapshot yeniden üretilmeli. `CommandDashboards` ekran sayısı 59; aynı anda ekran ekleyen dallarla bu sayı ve S1 sayıları yeniden toplanmalı.
