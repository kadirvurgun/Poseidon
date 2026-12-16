---
key: purchase-orders
title: Satın alma siparişleri
roles: [Purchasing, Technical Superintendent, Chief Engineer]
permissions: [purchase.read, purchase.price.read, purchase.buy, purchase.order.approve, stock.write]
related: [purchase-rfqs, purchase-approval-limits, stock-ledger, supplier-order-tracking]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bir tedarikçinin seçilen tekliflerinden sipariş oluşturur, şirket limitleri içinde onaylatır ve teslim alınanı kaydedersiniz.

## Kim kullanır
- **Satın alma:** siparişi hazırlar ve verildi olarak işaretler.
- **Limiti olan onaylayan:** siparişi onaylar.
- **Stok yetkisi olan gemi veya ambar personeli:** mal kabulü kaydeder. Fiyat görme yetkisi gerekmez; yetki yoksa fiyatlar **Gizlendi** görünür.

## Başlamadan önce
- Teklif isteğinde tedarikçi seçilmiş olmalıdır.
- Onay limitleri yürürlükte olmalıdır; **Sipariş onay limitleri** sayfasına bakın.

## Adım adım
1. **Yeni** veya teklif isteğindeki **Sipariş oluştur** ile başlayın; miktarları kontrol edin ve malzeme beyanı (MD) ya da tedarikçi uygunluk beyanı (SDoC) istenen satırları işaretleyin.
2. Siparişi onaya gönderin.
3. Başka bir kişi onaylar. Rol limiti yalnız bu siparişi değil, aynı talebin tüm siparişlerinin toplamını karşılamalıdır. Sipariş bu toplamı gösterir.
4. Siparişi tedarikçiye kendiniz iletin, sonra verildi olarak işaretleyin.
5. Mal gelince gelen ve hasarlı miktarları, yeri ve varsa farkın nedenini kaydedin.
6. Başka bir şey gelmeyecekse siparişi kapatın.

## Durumlar ne anlama gelir
- **Onay bekliyor:** kararı başka bir kişi verir.
- **Verildi:** bir kişi siparişin tedarikçiye ulaştığını kaydetti.
- **Kısmen teslim alındı:** bazı mallar hâlâ bekleniyor.
- **Teslim alındı, Kapalı:** başka teslimat beklenmiyor.

## Yapamazsınız / dikkat
- Talebi yazan, teklif veya döviz kuru kaydeden, tedarikçiyi seçen veya siparişi yazan kişiler onaylayamaz.
- Siparişi yazan veya değiştiren kişi mal kabulünü kaydedemez.
- Onaylı limit yoksa hiç kimse sipariş onaylayamaz.
- Siparişi revize etmek onayını kaldırır. Verildi işaretlenirken onay ve teklif yeniden denetlenir.
- Sipariş üstü mal yalnız onay limitlerindeki mal kabul toleransı kadar kabul edilir. Daha fazlası fark olarak kaydedilir; revize sipariş onaylanana kadar stoğa ve tutara girmez. O sipariş verildi olarak işaretlenince **Sipariş fazlası malı devral** adımını bir kez onaylayın; ikinci mal kabulü reddedilir.
- Sipariş, geminin aynı malzeme veya tedarikçi için diğer açık ya da yakın tarihli siparişlerini gösterir. Bilgi içindir; bu nedenle hiçbir şey reddedilmez.
- Hasarlı mal stoğa eklenmez ve bekleyen miktarda kalır. Katalog malzemesi olmayan satırlar stokta tutulmaz.
- Farklı para birimlerindeki tutarlar yalnız kaydedilmiş döviz kuruyla toplanır. Kur yoksa onay reddedilir.

## Sorun olursa
- **Yürürlükte onay limiti yok:** limitlerin yazılıp onaylanmasını isteyin.
- **Toplam limitinizin üstünde:** limiti daha yüksek bir kişiden onay isteyin.
- **Siparişler tek para biriminde toplanamıyor:** eksik döviz kurunu teklif isteğinde kaydedin.
- **Onay artık geçerli değil:** siparişi revize edip yeniden onaylatın.
- **Yer gerekli:** katalog malzemesinin nereye konduğunu seçin.
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
