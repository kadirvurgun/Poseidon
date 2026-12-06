---
key: training-plan
title: Eğitim planı
roles: [HR manager, Training coordinator, Master]
permissions: [training.read, training.plan, training.record, training.verify]
related: [competency-management, crew-qualification-review, position-definitions, crew-hr-dashboard]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Kişi ve gemi bazında eğitim plan kalemlerini tutar: gereksinim, son tarih, planlanan tarih, sağlayıcı ve durum. Bir gemi seçildiğinde eğitim matrisindeki eksikler plana alınabilir.

## Kim kullanır
- **İK yöneticisi / eğitim koordinatörü:** planı okur ve kalem ekler (`training.read`, `training.plan`).
- **Kaydı giren kişi:** tamamlanmayı kaydeder (`training.record`).
- **İkinci kişi:** tamamlanma kaydını doğrular (`training.verify`).

## Başlamadan önce
- Matris eksiklerini görmek için adresi bir gemiyle açın (`?vessel=`); bunun için mürettebat ve yetkinlik okuma yetkisi gerekir.

## Adım adım
1. **Yeni plan kalemi** ile kişi ve başlığı girin ya da bir matris eksiğini **Plana al** ile ekleyin.
2. Planlanan tarih ve sağlayıcıyı kaydedip **Takvime al** düğmesine basın.
3. Eğitim bitince tamamlanma tarihini **Tamamlandı kaydet** ile girin.
4. Başka bir kişi kaydı **Doğrula** ile doğrular.

## Durumlar ne anlama gelir
- **Planlandı / Takvime alındı:** açık kalem; son tarih geçtiyse **Gecikti** görünür.
- **Tamamlandı:** tamamlanma kaydedildi; doğrulama değildir.
- **Doğrulandı:** ikinci bir kişi kaydı kontrol etti; göreve uygunluk değildir.
- **Göreve uygunluk – burada belirlenmez:** uygunluğu yeterlilik incelemesinde bir insan karar verir.
- **İptal edildi:** gerekçeyle kapandı.

## Yapamazsınız / dikkat
- Tamamlanmayı kaydeden kişi aynı kaydı doğrulayamaz.
- Gelecek tarihli tamamlanma kaydedilemez.
- Yetkiniz olmayan veya yapılandırılmamış eksikler "eksik yok" olarak gösterilmez.

## Sorun olursa
- **Bu kişi için açık bir plan kalemi zaten var:** mevcut kalemi güncelleyin.
- **Takvime almak için tarih ve sağlayıcı gerekli:** önce bunları kaydedin.

## İlgili sayfalar
