---
key: admin-dashboard
title: Sistem yöneticisi panosu
roles: [Tenant Administrator]
permissions: [directory.read]
related: [user-admin, tenant-configuration, system-health, audit]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Sistem yöneticisi panosu kiracı yönetiminde bekleyen işleri gösterir: kabul edilmemiş davetler, gönderilemeyen davet e-postaları, karar bekleyen parametre değişiklikleri ve zamanında çalışmayan bildirim servisi.

## Kim kullanır
- **Tenant Administrator:** kullanıcı ve ayar işlerinin takılı kalmadığını görmek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa kiracının tamamı için açılır; gemi seçimi yoktur.

## Adım adım
1. Sayfayı açın. Üstte verinin hesaplandığı zaman yazar.
2. **Kabul edilmemiş kullanıcı davetleri** bölümünde kaydı açıp daveti yenileyin veya iptal edin.
3. **Gönderilemeyen davet e-postaları** bölümündeki nedeni okuyun ve gerekirse e-posta ayarlarını kontrol ettirin.
4. **Karar bekleyen parametre değişiklikleri** bölümünden değişikliği açıp inceleyin.
5. İşi bitirince sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Bu listede açık kayıt yok:** kaynak okundu ve açık kayıt bulunmadı. Yapılacak iş olmadığını kanıtlamaz.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.
- **Kaynak okunamadı:** liste şu anda gösterilemiyor. Yanındaki kod nedeni belirtir.
- **Süresi dolmuş:** davet bağlantısı artık kullanılamaz; yeni davet gerekir.
- **Hiç çalışmadı / Çalışması yarıda kaldı:** bildirim servisi beklenen zamanda iş yapmadı. Bildirimler gecikmiş olabilir.

## Yapamazsınız / dikkat
- Sayfa hiçbir kaydı değiştirmez ve yetki vermez. Listeler hazırlık, emniyet veya göreve uygunluk kararı değildir.
- Sayfada ad, e-posta adresi veya başka kişisel bilgi gösterilmez. Kişiyi yetkili olduğunuz kullanıcı ekranında açarsınız.
- Yönetici yetkisi operasyon veya emniyet kararı yetkisi vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
