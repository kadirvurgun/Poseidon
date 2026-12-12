---
key: spare-parts-catalog
title: Yedek parça kataloğu
roles: [Chief Engineer, Technical Superintendent]
permissions: [spare.read]
related: [inventory-stock, critical-spares, supplier-order-tracking]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Yedek parça kaydındaki parçaları kod, numara, ad, birim, kritiklik, bağlı ve uyumlu ekipman, üretici, sınırlar, tehlike durumu, raf ömrü ve tercih edilen tedarikçiyle listeler. Ayrı bir parça veritabanı değildir; **Kritik yedekler ve talepler** sayfasındaki aynı kayıttır.

## Kim kullanır
- **Chief Engineer / Technical Superintendent:** parça tanımlarını aramak için.

## Başlamadan önce
- Yedek parça okuma yetkisi (`spare.read`) gerekir.
- Sayfa yetki kapsamınızdaki bütün gemilerin kayıtlarıyla açılır; **Gemi** sütunu ve süzgeciyle daraltabilirsiniz.

## Adım adım
1. Bir satırı çift tıklayın ya da seçip **Görüntüle**'ye basın; kayıt kendi gemisinin sayfasında açılır.
2. Parçayı bu sayfadaki satırlarda **Ara** kutusuyla bulun; gerekirse **Sonraki** ile ilerleyin.
3. Ekipman kartını açmak için ekipman adına basın.
4. Tanımı değiştirmek için **Yedek parça kaydında düzenle** düğmesine basın.

## Durumlar ne anlama gelir
- **Yapılandırılmamış sınır:** en az veya en çok miktar belirlenmemiş.
- **Değerlendirilmedi:** parçanın tehlikesini kimse değerlendirmedi. "Tehlikeli değil" demek değildir.
- **Bu üründe tutulmayanlar:** kaynak analizde geçen ama kaydı veya bağlı kaynağı olmayan alanlar. Değerleri bilinmiyor; boş veya sıfır değildir.

## Yapamazsınız / dikkat
- Fiyat, para birimi ve satın alma siparişi ERP bilgisidir; burada girilmez. Tercih edilen tedarikçi, şirketin onaylı tedarikçi listesinden gelir.
- Arama yalnız açık sayfadaki 25 satırda çalışır.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
