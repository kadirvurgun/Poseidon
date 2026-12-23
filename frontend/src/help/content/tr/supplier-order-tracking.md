---
key: supplier-order-tracking
title: Tedarikçi ve sipariş takibi
roles: [Chief Engineer, Technical Superintendent]
permissions: [spare.read]
related: [critical-spares, inventory-stock, spare-parts-catalog]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Teknik talepleri ve onaylanan taleplerin ERP dışa aktarım referansını gösterir. Satın alma siparişi yalnız ERP sistemine aittir. Bağlı bir ERP sipariş kaynağı olmadığı için sipariş durumu bilinmiyor kalır.

## Kim kullanır
- **Technical Superintendent / Chief Engineer:** onaylanan talebin referansını ERP ekibiyle takip etmek için.

## Başlamadan önce
- Yedek parça okuma yetkisi (`spare.read`) gerekir.
- Sayfa yetki kapsamınızdaki bütün gemilerin kayıtlarıyla açılır; **Gemi** sütunu ve süzgeciyle daraltabilirsiniz.

## Adım adım
1. Bir satırı çift tıklayın ya da seçip **Görüntüle**'ye basın; kayıt kendi gemisinin sayfasında açılır.
2. Talebin durumunu ve onaylanan miktarı okuyun.
3. **ERP dışa aktarım referansı** değerini ERP ekibine iletin.
4. Talebi açmak için **Kaynak kaydı aç** düğmesine basın.

## Durumlar ne anlama gelir
- **ERP dışa aktarımı için onaylandı:** insan onayı kayıtlı; sipariş verildiği anlamına gelmez.
- **Sipariş durumu: Bilinmiyor:** ERP sipariş kaynağı bağlı değil.
- **Buradan sipariş verilmedi:** talep onaylanmamış veya reddedilmiş.
- **Bu üründe tutulmayanlar:** kaynak analizde geçen ama kaydı veya bağlı kaynağı olmayan alanlar. Değerleri bilinmiyor; boş veya sıfır değildir.

## Yapamazsınız / dikkat
- Sipariş, tedarikçi, fiyat veya teslim alma bilgisi girilmez.
- Teslimat tarihi tahmin edilmez.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
