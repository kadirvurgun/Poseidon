---
key: inventory-stock
title: Envanter ve stok
roles: [Chief Engineer, Technical Superintendent]
permissions: [spare.read]
related: [spare-parts-catalog, critical-spares, supplier-order-tracking]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Yedek parçaların beyan edilen son sayımını, sayımdan sonra kaydedilen kullanımını, beklenen miktarını ve stok durumunu gösterir. İkinci bir stok defteri yoktur; bilgiler yedek parça kaydından okunur.

## Kim kullanır
- **Chief Engineer / Technical Superintendent:** düşük stoğu ve sayılmamış parçaları görmek için.

## Başlamadan önce
- Yedek parça okuma yetkisi (`spare.read`) gerekir.
- Sayfa yetki kapsamınızdaki bütün gemilerin kayıtlarıyla açılır; **Gemi** sütunu ve süzgeciyle daraltabilirsiniz.

## Adım adım
1. Bir satırı çift tıklayın ya da seçip **Görüntüle**'ye basın; kayıt kendi gemisinin sayfasında açılır.
2. **Stok durumu** sütununu okuyun.
3. Son sayım tarihini ve sayımdan beri kullanılan miktarı karşılaştırın.
4. Yeni sayım için **Yedek parça kaydında düzenle** düğmesine basın.

## Durumlar ne anlama gelir
- **Stok bilinmiyor:** sayım beyan edilmemiş. Sıfır stok demek değildir.
- **Düşük stok:** beklenen miktar en az sınırda veya altında.
- **Minimumun üzerinde (beyan):** sayım beyanına dayanır; denetlenmiş stok değildir.
- **Asgariye göre eksik:** asgari miktara kadar eksik olan miktar. Sayım veya asgari sınır yoksa **Bilinmiyor** yazar.
- **Fark:** sayılan miktar eksi o anda beklenen miktar. İlk sayımda fark yoktur.
- **Bu üründe tutulmayanlar:** kaynak analizde geçen ama kaydı veya bağlı kaynağı olmayan alanlar. Değerleri bilinmiyor; boş veya sıfır değildir.

## Yapamazsınız / dikkat
- Bu sayfada sayım, giriş veya çıkış kaydedilmez.
- Ayrılmış ve kullanılabilir miktar ERP bilgisidir. Parti numarası ve son kullanma tarihi, yalnız son sayımda parçadan okunan bilgidir.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
