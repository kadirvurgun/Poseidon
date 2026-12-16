---
key: purchase-rfqs
title: Teklif istekleri
roles: [Purchasing, Technical Superintendent]
permissions: [purchase.read, purchase.price.read, purchase.buy]
related: [purchase-requisitions, purchase-orders, supplier-master]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Aynı satırlar için birden çok tedarikçiden teklif ister, teklifleri kaydeder, yan yana karşılaştırır ve satır başına tedarikçi seçersiniz.

## Kim kullanır
- **Satın alma:** isteği hazırlar, teklifleri kaydeder ve seçim yapar.
- **Fiyat görme yetkisi olan okuyanlar:** karşılaştırmayı görüntüler. Yetki yoksa teklifler gizlenir.

## Başlamadan önce
- Talep onaylı, tedarikçiler aktif olmalıdır.
- Satın alma yetkisi ve gemide düzenleme erişimi gerekir.

## Adım adım
1. **Yeni** ile onaylı talebi, satırları ve tedarikçileri seçin. Karşılaştırma para birimini belirleyin.
2. İsteği tedarikçilere kendiniz iletin, sonra gönderildi olarak işaretleyin. Sistem hiçbir şey göndermez.
3. Her teklifi kaydedin: referans, para birimi, geçerlilik tarihi ve satır başına birim fiyat ile teslim süresi.
4. Teklifler farklı para birimlerindeyse tarihi ve dayanağıyla bir döviz kuru kaydedin.
5. Her satır için tedarikçi seçin. Karşılaştırılabilen en düşük fiyat dışındaki her seçim gerekçe ister.
6. Seçilen her tedarikçi için **Sipariş oluştur** düğmesini kullanın.

## Durumlar ne anlama gelir
- **En düşük:** karşılaştırılabilen teklifler içindeki en düşük fiyat.
- **Karşılaştırılamıyor: döviz kuru yok:** fiyat başka para biriminde ve kur kaydedilmemiş.
- **Teklifin süresi doldu:** geçerlilik tarihi geçti; teklif seçilemez.

## Yapamazsınız / dikkat
- Sistem tedarikçi seçmez ve döviz kuru aramaz.
- Kaydedilen teklif değiştirilemez; yenisini kaydedin. Yanlış döviz kuru **Düzelt** ve gerekçe ile düzeltilir; eski kur listede kalır ve iki para birimi değişmez.
- Teklif veya kur kaydeden kişi siparişi onaylayamaz.
- Bazı teklifler karşılaştırılamıyorsa en düşük teklif için de gerekçe gerekir.

## Sorun olursa
- **Gerekçe gerekli:** bu teklifin neden seçildiğini yazın.
- **Teklifin süresi doldu:** tedarikçinin yeni teklifini kaydedin.
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
