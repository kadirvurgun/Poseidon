# NP-12 — Satın alma ve stok

Durum: yerel paket, **kabul edilmedi**. Dal `feature/np-purchasing-20261215` (taban `c6b17ba4`). Push, PR, deploy ve bağımsız QA yok.

## Ne yapar
Gemi veya ofis malzemeyi uçtan uca satın alır ve stoklar: talep → teklif isteği → tedarikçi teklifleri → yan yana karşılaştırma → sipariş → mal kabul → stok hareketi.

| Ekran | Adres | İçerik |
|---|---|---|
| Tedarikçiler | `/app/supplier-master` | Kod, ad, para birimi, kategoriler, kişiler, durum; onaylı `SUPPLIER_LIST` kuralından aktarım |
| Stok yerleri | `/app/stock-locations` | Gemi ve kara depoları, iç içe |
| Stok ve hareketler | `/app/stock-ledger` | Bakiye listesi; sayım, çıkış, transfer, düzeltme; asgari/azami; kritik yedek bağı |
| Satın alma talepleri | `/app/purchase-requisitions` | Katalog veya serbest metin satırlar; elle, kritik yedek önerisinden veya iş emrinden |
| Teklif istekleri | `/app/purchase-rfqs` | Çok tedarikçi, teklif kaydı, karşılaştırma, kur kaydı, satır bazında seçim |
| Satın alma siparişleri | `/app/purchase-orders` | Revizyon, onay, verildi kaydı, mal kabul, MD/SDoC bayrakları |
| Sipariş onay limitleri | `/app/purchase-approval-limits` | Rol + gemi + para birimi + tutar; sürümlü, ikinci kişi onaylar |

Her ekran gridle açılır. Gemi kayıtlarında tüm gemiler varsayılandır ve gemi filtresi vardır. Yapılamayan adım nedeniyle birlikte görünür.

## Kurallar
- **Stok:** bakiye yalnız hareketlerin toplamıdır. Hareket değişmez ve silinmez. Bakiye eksiye inmez. Hareketi olmayan malzeme **bilinmiyor** görünür, sıfır değil.
- **Para:** tutar ondalık, para birimi açık ISO kodudur. Farklı para birimleri toplanmaz. Karşılaştırma yalnız kaydedilmiş doğrudan kurla çevirir; kur yoksa karşılaştırılamadığını söyler.
- **Seçim gerekçesi:** karşılaştırılabilen en düşük teklif dışında her seçim gerekçe ister. Geçerli başka bir teklif karşılaştırılamıyorsa en düşük için de istenir.
- **Onay:** talebi yazan, tedarikçiyi seçen ve siparişi yazan kişiler siparişi onaylayamaz. Onaylı limit yoksa kimse onaylayamaz ve ekran bunu açıklar.
- **Mal kabul:** kısmi, fazla ve hasarlı miktar ile fark nedeni. Kabul edilen katalog malzemesi stok hareketi yazar. Hasarlı mal beklenen miktarda kalır.

## API
- `/api/v1/purchasing/suppliers` (liste, kaydet, durum, `import`), `/requisitions`, `/rfqs` (`quotations`, `awards`, `steps`), `/exchange-rates`, `/orders` (`steps`, `receipts`), `/approval-limits` (`decision`)
- `/api/v1/stock/locations` (`status`, `levels`), `/balances`, `/movements`, `/spare-links`
- Komutlar `Idempotency-Key`, CSRF ve `expectedVersion` ister; gemi kayıtlarında `?vesselId=` taşır.
- Migration: `20261215181638_PurchasingAndStock`.

## Yetkiler
`purchase.read`, `purchase.request`, `purchase.request.approve`, `purchase.buy`, `purchase.order.approve`, `supplier.write`, `stock.read`, `stock.write`. Hiçbir hazır rol paketine eklenmedi; kime verileceği müşteri kararıdır. Gemi yazımı ayrıca gemide düzenleme erişimi ister. Limitler `config.draft` / `config.approve` ile yazılır ve onaylanır.

## Kararlar
1. **ERP sınırı (63.01) ile çelişki:** 63.01 ve mevcut `supplier-order-tracking` metni siparişin yalnız ERP'de tutulduğunu söyler. NP-12 görevi yerleşik satın alma ister. Kritik yedek onayının ERP dışa aktarım referansı aynen kaldı; yerleşik siparişler ayrı ekrandadır ve eski ekranlar ona bağlanır. PO'nun onaylaması gerekir.
2. **Limitler ayrı sürümlü tablodur**, `CompanyRule` türü değildir; para, rol ve gemi alanları tipli ve kısıtlıdır. Gemi limiti aynı rol ve para biriminin genel limitinin yerine geçer. Limite sığdırmak için çevrim yapılmaz.
3. **Kritik yedek bağı** kişi kararıdır ve geri alınamaz. Birim aynı olmalıdır. Eski beyan sayımı kopyalanmaz; açılış sayımını kişi yapar.
4. **Dış gönderim yok.** "Gönderildi" ve "Verildi" alıcının kaydıdır.
5. **Onaylı tedarikçi listesi** yakıt ve kritik yedek ekranlarında geçerli kalır. Ana kayıtta bulunmak kalite onayı değildir.
6. Örnek limitler onaylanamaz; örnek veride doğrulanmış kanıt veya onay yoktur.

## NP-13 için hazır yüzey
`PurchasePolicy.LineMatch` satır bazında sipariş edilen, kabul edilen ve para birimli fiyatı verir. Bütçe, fatura, üçlü eşleştirme ve tedarikçi portalı yapılmadı.

## Doğrulama
| Kontrol (yerel, 15–16.12.2026) | Sonuç |
|---|---|
| API testleri derlemesi (Release API dahil ilk turda) | 0 uyarı, 0 hata |
| API `Requirement=NP-12` (gerçek PostgreSQL) | 6/6 |
| API `Requirement=DEV-110` (kritik yedek, iş emri) / `MD-04` (parça kataloğu) | 3/3, 7/7 |
| API koruma testleri (hedefler, yetki listesi, serializable, S1 kapsamı, uç nokta profilleri, çevrimdışı politika) | 26/26 |
| Persistence: satın alma depolama, model eşliği, hizmet dışı gemi | 11/11 |
| Domain: satın alma kuralları, roller, kritik yedek | 67/67 |
| `tsc -b`, eslint (ürün, yardım, lib) | 0 hata |
| Yeni ekran testleri `PurchasingWorkspaces.test.tsx` | 18/18 |
| Tüm vitest | 5293/5297; 4 başarısız (aşağıda) |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated`, `test_project_status_consistency` | OK (6, 1, 4, 7) |

Başarısız vitest testleri:
1. `src/product/menu-v2.test.ts` › "places every server destination key…": yedi yeni ekranın menü yeri henüz yok (aşağıya bakın).
2. `src/product/DailyReportWorkspace.test.tsx` ve `src/product/S10WpaAssurance.test.tsx`, birer test: 5 sn zaman aşımı. Ayrı koşuda geçti; önceki tam koşuda da geçmişti.
3. `src/i18n/code-option-labels.test.ts` › "distinguishes an explicit NONE declaration…": 5 sn sınırında. Önceki tam koşuda geçti, ayrı koşularda kimi zaman geçti kimi zaman kaldı. Taban dalın kataloglarıyla da aynı süre ölçüldü (5012–5027 ms), yani NP-12 kaynaklı değil. Test ve süre sınırı değiştirilmedi.

`code-label-backend.test.ts` iki alan adını (`count`, `unit`) hata kodu sanıyordu. Bunlar kod olmadığı için kataloglara cümle eklenmedi; iki backend satırı alan adını ayrı yazacak şekilde düzenlendi. Gerçek kodlar (`stock_in_ledger`, `part_unit_in_use`) 17 dilde vardır.

## DEFERRED / bilinen sınırlar
- Tam Domain, Persistence ve API koşuları, Playwright, CI ve bağımsız QA yapılmadı.
- Menü yeri: `menu-v2.ts` bu pakette değiştirilmedi. İstenen yer: **Satın alma** altında talepler, teklif istekleri, siparişler; **Yedek ve stok** altında stok ve hareketler; **Tanımlamalar** altında tedarikçiler, stok yerleri ve sipariş onay limitleri. O zamana kadar `src/product/menu-v2.test.ts` › "places every server destination key and every lens-only key once, each with a localized label" başarısızdır.
- Listeler en yeni 500 kaydı gösterir ve daha fazlası varsa bunu söyler.
- İş emri ve kritik yedek önerisi seçimi ilk sayfadaki kayıtları sunar.
- Belge yükleme yoktur: MD/SDoC yalnız istendiğini belirten bayraktır; belgenin alındığını göstermez.
- TR ve EN yardım metinleri `reviewed: false`. Diğer dillerde yardım metni yok; EN gösterilir. 17 dildeki ekran metinlerinin anadil incelemesi yapılmadı.
