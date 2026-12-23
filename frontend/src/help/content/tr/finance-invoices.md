---
key: finance-invoices
title: Faturalar ve ödemeler
roles: [Purchasing, Management, Technical Superintendent]
permissions: [finance.read, finance.invoice.write, finance.invoice.approve, finance.payment.write]
related: [purchase-orders, finance-budgets, supplier-portal-links, finance-settings]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Tedarikçilerden gelen alış faturalarını ve müşterilere kesilen satış faturalarını kaydeder, bir alış faturasını siparişi ve teslim alınan mallarla karşılaştırır, onaylatır ve yapılan ödemeleri kaydedersiniz.

## Kim kullanır
- **Fatura yazma yetkisi olan kişi:** faturayı kaydeder.
- **Fatura onay yetkisi olan başka bir kişi:** faturayı ödeme için onaylar.
- **Ödeme yetkisi olan kişi:** ödeme POSEIDON dışında yapıldıktan sonra kaydeder.

## Başlamadan önce
- **Finans ayarları** sayfasında ana para birimini ve eşleştirme toleranslarını onaylatın. Tolerans yoksa siparişinden farklı bir fatura onaylanamaz.
- Alış faturası için tedarikçi ve varsa satın alma siparişi kayıtlı olmalıdır.

## Adım adım
1. **Alış faturaları** veya **Satış faturaları** sekmesini, ardından **Yeni**yi seçin.
2. Tedarikçiyi (ve siparişi) ya da müşteriyi seçin; düzenleyenin fatura numarasını, tarihleri ve vergiyle birlikte satırları faturada yazdığı gibi girin. Taslak eksik olabilir. Kaydedin.
3. Onaya gönderin. Sayfa sipariş, mal kabul ve faturanın üçlü eşleştirmesini gösterir.
4. Başka bir kişi onaylar. Fatura eşleşmiyorsa onaylayan bir gerekçe girer.
5. Para ödendiğinde tarih, tutar, yöntem ve referansla **Ödeme kaydet**i seçin. Fatura ödenene kadar diğer ödemeleri kaydedin.
6. Yanlış bir ödeme gerekçeyle ters kayıtla kapatılır. Asla silinmez.

## Durumlar ne anlama gelir
- **Taslak, Gönderildi:** henüz onaylanmadı.
- **Onaylı:** ödenebilir; bütçede gerçekleşen olarak sayılır.
- **Reddedildi, İptal edildi:** kayıt için saklanır.
- **Ödenmedi, Kısmen ödendi, Ödendi, Vadesi geçti:** onaylı bir faturanın ödeme durumu.
- **Eşleşme: Eşleşti, Tolerans içinde, Eşleşmiyor:** onaylı toleranslarla karşılaştırıldı.
- **Eşleşme: Bilinmiyor:** fatura farklı ve bunun kabul edilebilir olup olmadığını söyleyen onaylı bir tolerans yok. Bilinmiyor hiçbir zaman eşleşti gösterilmez.

## Yapamazsınız / dikkat
- Faturayı kaydeden kişi onu asla ödeme için onaylayamaz. Aynı kişinin başka bir hesabı da tespit edilir ve reddedilir.
- Bu kontrol kişileri karşılaştırır; bu yüzden İK her hesabı önce kişisine bağlamalıdır. Onaylı bağlantısı olmayan onaylayan reddedilir; kaydedenin onaylı bağlantısı yoksa fatura da onaylanamaz.
- Fiyat yetkisi (`purchase.price.read`) olmayan kişi üçlü eşleştirmede sipariş fiyatını gizli olarak görür, asla sıfır olarak değil.
- Tedarikçi portalından kabul edilen bir fatura, onu kabul eden kişi tarafından kaydedilmiş sayılır.
- Ödemeler yalnız kayıttır. POSEIDON'un banka entegrasyonu yoktur ve hiçbir bankaya bir şey göndermez.
- Başka para birimindeki toplamlar yalnız kaydedilmiş kurla çevrilir; aksi halde tutar bilinmiyor gösterilir.
- POSEIDON yasal bir muhasebe defteri değildir: büyük defter, yevmiye kaydı veya vergi beyannamesi yoktur; vergi hesaplanmaz.

## Sorun olursa
- **Toleranslar onaylı değil:** önce **Finans ayarları**nı onaylatın.
- **Gerekçe gerekli:** fatura eşleşmiyor; yine de neden onaylandığını yazın.
- **Bu numaralı bir fatura zaten var:** mevcut faturayı açın.
- **Ödeme açık tutardan fazla veya ileri tarihli:** tutarı veya tarihi düzeltin.
- **Faturanın ödemeleri var:** faturayı iptal etmeden önce onları ters kayıtla kapatın.
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
