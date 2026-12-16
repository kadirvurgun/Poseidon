# NP-12 — Satın alma ve stok

Durum: yerel paket, **kabul edilmedi**. Dal `feature/np-purchasing-20261215` (taban `c6b17ba4`). Push, PR ve deploy yok. Bağımsız QA 6441639e sürümünü 12 bulguyla reddetti; bulgular düzeltildi (aşağıda), yeniden QA yapılmadı.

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
- **Para:** tutar ondalık, para birimi açık ISO kodudur. Her satır tutarı ve her çevrilen tutar para biriminin en küçük birimine, yarımlar sıfırdan uzağa yuvarlanır; toplam bu yuvarlanmış tutarların toplamıdır. Farklı para birimleri yalnız kayıtlı kurla toplanır. Karşılaştırma yalnız kaydedilmiş doğrudan kurla çevirir; kur yoksa karşılaştırılamadığını söyler.
- **Seçim gerekçesi:** karşılaştırılabilen en düşük teklif dışında her seçim gerekçe ister. Geçerli başka bir teklif karşılaştırılamıyorsa en düşük için de istenir.
- **Onay:** talebi yazan, teklif veya kur kaydeden, tedarikçiyi seçen ve siparişi yazan kişiler siparişi onaylayamaz. Limit, aynı talebin ve teklif isteğinin iptal edilmemiş tüm siparişlerinin toplamıyla karşılaştırılır; toplam onaylayana gösterilir. Aynı geminin başka taleplerinden gelen, aynı malzemeli veya aynı tedarikçili açık siparişler ve son 90 günün tamamlananları da onaylayana bilgi olarak gösterilir; bu liste hiçbir şeyi reddetmez. Tek para biriminde hesaplanamazsa onay nedeniyle reddedilir. Verildi adımı onayı ve teklif süresini yeniden denetler. Onaylı limit yoksa kimse onaylayamaz ve ekran bunu açıklar.
- **Mal kabul:** kısmi, fazla ve hasarlı miktar ile fark nedeni. Kabul, sipariş miktarı artı onaylı limitlerdeki tolerans yüzdesini aşamaz (değer yoksa 0). Fazlası fark kaydıdır; revize sipariş onaylanana kadar stoğa ve tutara girmez. Revize sipariş verilince fazlası **tek onaylı adımla** devralınır: miktar fazladan düşülür, kabul ve stok bir kez artar. Devralınacak fazla varken aynı satıra yeni kabul yazılamaz. Siparişi yazan veya son değiştiren kişi kabulünü kaydedemez. Kabul zamanı gelecekte veya siparişin verilmesinden önce olamaz. Kabul edilen katalog malzemesi stok hareketi yazar. Hasarlı mal beklenen miktarda kalır.
- **Bağlı kritik yedek:** bağdan sonra stok yalnız hareketlerden gelir. İş emrinde kullanılıp çıkışı yapılmamış miktar ayrı gösterilir ve miktar bazında düşülür; sonraki sayımın kapsadığı kullanım yeniden düşülmez. Kullanımın bakiyede olup olmadığı bilinemiyorsa (sayımdan sonra düzeltme, yerlerden yalnız birinin sayılması) veya sonuç eksiye inecekse hiçbir şey düşülmez: bakiye ve çıkışı yapılmamış kullanım yan yana, **Tüketim çözümlenemedi** durumuyla gösterilir. Tüm yerlerin sayımı durumu giderir.
- **Fiyat:** fiyat ve teklifleri yalnız `purchase.price.read` yetkisi olan görür. Diğerlerine sunucu alanları göndermez ve gizlendiğini belirtir.
- **Kur düzeltme:** yanlış kur gerekçeli yeni kayıtla değiştirilir; eskisi geçmişte kalır ve kullanılmaz. Düzeltme aynı iki para birimi için yapılır.

## API
- `/api/v1/purchasing/suppliers` (liste, kaydet, durum, `import`), `/requisitions`, `/rfqs` (`quotations`, `awards`, `steps`), `/exchange-rates`, `/orders` (`steps`, `receipts`, `excess`), `/approval-limits` (`decision`)
- `/api/v1/stock/locations` (`status`, `levels`), `/balances`, `/movements`, `/spare-links`
- Listeler sunucuda sayfalanır (`q`, `page`, `pageSize` ≤ 100, `sort`, `dir`, `state`, `vesselId`) ve toplamı verir. Arama İ/I/ı/i ayrımı yapmaz. Tekil okuma: `/purchasing/suppliers/{id}`, `/stock/locations/{id}`, `/stock/balances/{locationId}/{itemId}`.
- `/api/v1/purchasing/choices/{kind}`: seçim alanları için sunucu araması (en çok 20 sonuç, toplam sayıyla; `id` ile tek kayıt).
- Komutlar `Idempotency-Key`, CSRF ve `expectedVersion` ister; gemi kayıtlarında `?vesselId=` taşır.
- Migration: `20261216031900_PurchasingAndStock`. Geri alma, kur ve yedek bağı dahil herhangi bir kayıt varsa reddedilir.

## Yetkiler
`purchase.read`, `purchase.price.read`, `purchase.request`, `purchase.request.approve`, `purchase.buy`, `purchase.order.approve`, `supplier.write`, `stock.read`, `stock.write`. Hiçbir hazır rol paketine eklenmedi; kime verileceği müşteri kararıdır. Gemi yazımı ayrıca gemide düzenleme erişimi ister. Limitler `config.draft` / `config.approve` ile yazılır ve onaylanır.

## Kararlar
1. **ERP sınırı (63.01):** 63.01 ve mevcut `supplier-order-tracking` metni siparişin yalnız ERP'de tutulduğunu söyler. NP-12 görevi yerleşik satın alma ister. Kritik yedek onayının ERP dışa aktarım referansı aynen kaldı; yerleşik siparişler ayrı ekrandadır ve eski ekranlar ona bağlanır. Yerleşik satın almanın kapsamda olduğunu ürün sahibi doğruladı.
2. **Limitler ayrı sürümlü tablodur**, `CompanyRule` türü değildir; para, rol ve gemi alanları tipli ve kısıtlıdır. Gemi limiti aynı rol ve para biriminin genel limitinin yerine geçer. Toplam, limitin para birimine yalnız kayıtlı doğrudan kurla çevrilir.
3. **Kritik yedek bağı** kişi kararıdır ve geri alınamaz. Birim aynı olmalıdır. Eski beyan sayımı kopyalanmaz; açılış sayımını kişi yapar.
4. **Dış gönderim yok.** "Gönderildi" ve "Verildi" alıcının kaydıdır.
5. **Onaylı tedarikçi listesi** yakıt ve kritik yedek ekranlarında geçerli kalır. Ana kayıtta bulunmak kalite onayı değildir.
6. Örnek limitler onaylanamaz; örnek veride doğrulanmış kanıt veya onay yoktur.

## NP-13 için hazır yüzey
`PurchasePolicy.LineMatch` satır bazında sipariş edilen, kabul edilen ve para birimli fiyatı verir. Bütçe, fatura, üçlü eşleştirme ve tedarikçi portalı yapılmadı.

## Doğrulama
| Kontrol (yerel, 16.12.2026, N1–N6 notlarından sonra) | Sonuç |
|---|---|
| API Release derlemesi, API/Persistence/Domain test derlemeleri | 0 uyarı, 0 hata |
| `has-pending-model-changes` | bekleyen model değişikliği yok |
| API `Requirement=NP-12` (gerçek PostgreSQL) | 20/20 (N1–N6 için 5 yeni koşu dahil) |
| API `Requirement=DEV-110` / `MD-04` | 3/3, 7/7 |
| `RiskCommands` kullanan diğer alanlar: risk `DEV-105`, risk şablonu `DEV-106`, gemi kayıtları `SHIP-RECORD-BOOKS`, değişiklik yönetimi | 4/4, 2/2, 5/5, 13/13 |
| API koruma testleri | 26/26 |
| Persistence: satın alma depolama (geri alma koruması dahil), model eşliği, hizmet dışı gemi | 12/12 |
| Persistence: ret kodu ve denetim kodu koruması | 6/6 |
| Domain: satın alma kuralları, roller, kritik yedek, iş emri | 78/78 |
| `tsc -b`, eslint (ürün, yardım, lib) | 0 hata |
| Vitest, hedefli 55 dosya (satın alma ekranları, i18n, yardım, menü, rota, teknik ekranlar) | 2236/2237; tek hata menü yeri (aşağıda) |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated`, `test_project_status_consistency` | OK (6, 1, 4, 7) |

Tüm vitest koşusu bu turda çalıştırılmadı; QA düzeltmeleri turunda **tamamlanmadı**: makine yükü nedeniyle yaklaşık yarısında (187/373 dosya) durduruldu. O bölümde görülen sekiz hatanın altısı (`code-option-labels` 1, `CertificateWorkspace` 1, `WorkflowWorkspace` 4 zaman aşımı; hepsi yaklaşık 5 sn sınırında) ile yeni bir yerleşim testi, hedefli koşuda geçti. Kalan tek hata `src/product/menu-v2.test.ts` menü yeridir.

## Bağımsız QA bulguları (6441639e)
On iki bulgu da doğrulandı, itiraz yok. Hepsi düzeltildi: 1 fazla kabul ve görev ayrılığı, 2 bölünmüş sipariş toplamı, 3 bağlı yedek stoku, 4 sunucu sayfalaması, 5 teklif/kur kaydedenin onayı, 6 fiyat yetkisi, 7 sunucu aramalı seçimler, 8 önerinin katalog malzemesi, 9 kur kimliği ve düzeltme, 10 verildi denetimi, yuvarlama, uzunluklar ve geri alma, 11 kabul zamanı, 12 araç çubuğunda İptal/Pasife al.
Yerleşim: grid üstünde başlık satırı, varsa tek not satırı ve filtre etiketleri vardır. Kaydın durumu artık bilgi düğmesinin arkasında değil, sayfada görünür.

`code-label-backend.test.ts` iki alan adını (`count`, `unit`) hata kodu sanıyordu. Bunlar kod olmadığı için kataloglara cümle eklenmedi; iki backend satırı alan adını ayrı yazacak şekilde düzenlendi. Gerçek kodlar (`stock_in_ledger`, `part_unit_in_use`) 17 dilde vardır.

## Kabul sonrası notlar (dbb62d5e)
- **N1** Ortak komut yardımcısı (`RiskCommands`): işlem bitişinde gelen veritabanı çakışması artık 500 değil 409 verir; başka bitiş hataları 503 kalır.
- **N2** NP-12 aramalarının tümü ve malzeme kataloğu Türkçe harfleri iki yönde eşler.
- **N3** Başka taleplerin benzer siparişleri onaylayana gösterilir. **N4** Kur düzeltmesi para birimi çiftini korur.
- **N5** Bağlanamayan kullanım düşülmez, ayrı gösterilir. **N6** Fazla, tek onaylı adımla devralınır.

## DEFERRED / bilinen sınırlar
- Tam Domain, Persistence ve API koşuları, Playwright, CI ve bağımsız QA yapılmadı.
- Menü yeri: `menu-v2.ts` bu pakette değiştirilmedi. İstenen yer: **Satın alma** altında talepler, teklif istekleri, siparişler; **Yedek ve stok** altında stok ve hareketler; **Tanımlamalar** altında tedarikçiler, stok yerleri ve sipariş onay limitleri. O zamana kadar `src/product/menu-v2.test.ts` › "places every server destination key and every lens-only key once, each with a localized label" başarısızdır.
- Belge yükleme yoktur: MD/SDoC yalnız istendiğini belirten bayraktır; belgenin alındığını göstermez.
- TR ve EN yardım metinleri `reviewed: false`. Diğer dillerde yardım metni yok; EN gösterilir. 17 dildeki ekran metinlerinin anadil incelemesi yapılmadı.
