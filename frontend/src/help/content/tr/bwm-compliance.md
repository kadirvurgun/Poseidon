---
key: bwm-compliance
title: Balast suyu kayıtları
roles: [Master, Chief Engineer, Regulatory / Assurance]
permissions: [certificate.read, daily.deck.read, operations.record.read, operations.record.write, operations.record.verify, env.book.acceptance.verify]
related: [certificate-command-center, deck-daily-log, environmental-ops, environmental-records]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, bir geminin balast suyu sertifikalarını ve güverte jurnallerine yazılan balast işlemlerini gösterir.

Bu sayfadaki **Gemi kayıtları** paneli balast suyu kayıt defteri, balast suyu planı ve arıtma sistemi ile elektronik defter kabulü içerir. Her kayıt, gemi için tutulan bir şirket kaydıdır.

## Kim kullanır
- **Master ve Chief Engineer:** son balast yazılarını sertifikayla birlikte görmek için.
- **Regulatory / Assurance:** dosyası veya tarihi olmayan sertifikaları bulmak için.

## Başlamadan önce
- Sertifika okuma yetkisi (`certificate.read`) gerekir.
- Balast yazıları için güverte jurnali okuma yetkisi (`daily.deck.read`) gerekir.
- Sayfa yalnız, sahibi olan modülde zaten okuyabildiğiniz kayıtları gösterir.
- Gemi kayıtlarını okumak için `operations.record.read`, yazmak için `operations.record.write`, doğrulamak için `operations.record.verify` yetkisi gerekir.
- Elektronik defter kabulüne ilişkin şirket kaydı yalnız hiçbir rol paketinde bulunmayan `env.book.acceptance.verify` yetkisiyle ve değiştirebileceğiniz bir gemi için doğrulanır.

## Adım adım
1. Sayfayı açın ve bir gemi seçin.
2. **Balast suyunu anan sertifikalar** bölümünde tarihlere ve dosyaya bakın.
3. **Güverte jurnallerindeki balast faaliyeti** bölümünde son yazıları okuyun.
4. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
5. **Gemi kayıtları** panelinde kayıt türünü seçin, bir taslak yazın (her alan değeriyle bilinir, gerekçesiyle bilinmiyor olarak işaretlenir ya da cevapsız kalır), gönderin ve başka bir kişinin doğrulamasını bekleyin. Düzeltme yeni bir sürümdür; eski metin geçmişte okunabilir kalır.

## Durumlar ne anlama gelir
- **İnsan doğrulaması:** bir kişinin beyan edilen alanlar için kaydettiği sonuçtur. Bayrak veya klas onayı değildir.
- **Sertifika dosyası bağlanmamış:** kaydın belgesi yoktur. Eklemek için sertifika merkezini açın.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.
- **Taslak / Gönderildi / İade edildi / Doğrulandı / Sonuçsuz / Geri çekme istendi / Geri çekildi / Vazgeçildi:** gemi kaydının durumudur. Bir kaydın herhangi bir sürümünü yazan, değiştiren veya gönderen kişi onu doğrulayamaz.
- **Toplam bilinmiyor:** bir miktar eksik veya itirazlıdır ya da birimler farklıdır. Bilinmeyen asla sıfır sayılmaz.

## Yapamazsınız / dikkat
- Sayfa balast suyu kayıt defterinin yerine geçmez. Üründe arıtma sistemi testleri veya numuneler için kayıt yoktur.
- Liste sertifikaları yalnız beyan edilen ad, tür ve dayanaktaki sözcüklerle bulur. Bu sözcükleri içermeyen sertifika, sertifika kaydı sayfasındadır.
- Eksik veya bilinmeyen değer uyumlu anlamına gelmez. Sayfa uyum hükmü vermez.
- **Gemi kayıtları** paneli dışında sayfa yalnız okur. Hiçbir şey yetki vermez.
- Elektronik kayıt defteri bir şirket kaydıdır. Şirket kabulü kendi belgesi olarak kaydetmedikçe ve başka bir kişi doğrulamadıkça sayfa "Bayrak Devleti kabulü kaydedilmedi" gösterir; sayfa hiçbir zaman Bayrak Devleti onayı iddia etmez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
