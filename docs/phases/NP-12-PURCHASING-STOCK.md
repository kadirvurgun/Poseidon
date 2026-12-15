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
<!-- VERIFICATION -->

## DEFERRED / bilinen sınırlar
- Tam Domain, Persistence, API ve vitest koşuları, Playwright, CI ve bağımsız QA yapılmadı.
- Menü yeri: `menu-v2.ts` bu pakette değiştirilmedi. İstenen yer: **Satın alma** altında talepler, teklif istekleri, siparişler; **Yedek ve stok** altında stok ve hareketler; **Tanımlamalar** altında tedarikçiler, stok yerleri ve sipariş onay limitleri. O zamana kadar `src/product/menu-v2.test.ts` › "places every server destination key and every lens-only key once, each with a localized label" başarısızdır.
- Listeler en yeni 500 kaydı gösterir ve daha fazlası varsa bunu söyler.
- İş emri ve kritik yedek önerisi seçimi ilk sayfadaki kayıtları sunar.
- Belge yükleme yoktur: MD/SDoC yalnız istendiğini belirten bayraktır; belgenin alındığını göstermez.
- TR ve EN yardım metinleri `reviewed: false`. Diğer dillerde yardım metni yok; EN gösterilir. 17 dildeki ekran metinlerinin anadil incelemesi yapılmadı.
