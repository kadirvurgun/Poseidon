---
key: crew-hr-dashboard
title: İK yönetici panosu
roles: [Shore Operations]
permissions: [hr.dashboard.read]
related: [people-workspace, training-plan, crew-qualification-review, crew-assignments]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Şirket ve gemi bazında kişi sayısını, süresi dolacak sözleşme ve sertifikaları, bekleyen izinleri, geciken eğitimleri ve açık yeterlilik incelemelerini sunucu hesabıyla gösterir.

## Kim kullanır
- **İK yöneticisi:** panoyu okur (`hr.dashboard.read`); her gösterge ayrıca kendi kaynağının okuma yetkisini ister.

## Başlamadan önce
- Süre penceresi 60 gündür; sayılar bugünün tarihine göre hesaplanır.

## Adım adım
1. Panoyu açın.
2. Bir göstergenin **Kaynağı aç** düğmesiyle ayrıntı ekranına gidin.
3. Kişi sayılarını şirket ve gemi tablolarında inceleyin.

## Durumlar ne anlama gelir
- **Sayı:** kaynak okunabildi ve hesaplandı.
- **Yetki yok (veri yok):** bu kaynağı okuma yetkiniz yok; sıfır anlamına gelmez.
- **Yapılandırılmadı (veri yok):** kaynak kuralı (ör. mürettebat atama kuralı) tanımlı değil.

## Yapamazsınız / dikkat
- Pano bir karar veya onay vermez; yalnız sayıları gösterir.
- Bitiş tarihi olmayan sertifikalar "süresi dolmayan" sayılmaz; ayrı gösterilir.

## Sorun olursa
- **Erişim yok:** yöneticinizden `hr.dashboard.read` yetkisini isteyin.

## İlgili sayfalar
