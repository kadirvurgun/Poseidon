---
key: isps-security
title: ISPS sertifikaları
roles: [Master, DPA / HSEQ]
permissions: [certificate.read, operations.record.read, operations.record.write, operations.record.verify, document.isps.read]
related: [certificate-command-center, solas-chapters, renewal-workflow]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, beyan edilen adı, türü veya dayanağı ISPS Kodunu anan sertifikaları listeler.

Bu sayfadaki **Gemi kayıtları** paneli geminin güvenlik kayıtları içerir. Her kayıt, gemi için tutulan bir şirket kaydıdır.

## Kim kullanır
- **Master:** bu sertifikaların tarihlerini ve dosyasını görmek için.
- **DPA / HSEQ:** tüm gemiler için izlemek üzere.

## Başlamadan önce
- Sertifika okuma yetkisi (`certificate.read`) gerekir.
- Sayfa yalnız, sahibi olan modülde zaten okuyabildiğiniz kayıtları gösterir.
- Gemi kayıtlarını okumak için `operations.record.read`, yazmak için `operations.record.write`, doğrulamak için `operations.record.verify` yetkisi gerekir. Güvenlik kayıtları ayrıca güvenlik belgesi yetkisini (`document.isps.read`) ister.

## Adım adım
1. Sayfayı açın. Bir gemi seçin veya tüm gemilerde bırakın.
2. **ISPS Kodunu anan sertifikalar** bölümünde numaraya, düzenleyene ve bitiş tarihine bakın.
3. Dosyası veya tarihi olmayan satırları bulun.
4. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
5. **Gemi kayıtları** panelinde kayıt türünü seçin, bir taslak yazın (her alan değeriyle bilinir, gerekçesiyle bilinmiyor olarak işaretlenir ya da cevapsız kalır), gönderin ve başka bir kişinin doğrulamasını bekleyin. Düzeltme yeni bir sürümdür; eski metin geçmişte okunabilir kalır.

## Durumlar ne anlama gelir
- **İnsan doğrulaması:** bir kişinin beyan edilen alanlar için kaydettiği sonuçtur. Bayrak veya klas onayı değildir.
- **Sertifika dosyası bağlanmamış:** kaydın belgesi yoktur. Eklemek için sertifika merkezini açın.
- **Tarih girilmemiş:** kayıtta tarih yoktur. Durum bilinmiyor.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.
- **Taslak / Gönderildi / İade edildi / Doğrulandı / Sonuçsuz / Geri çekme istendi / Geri çekildi / Vazgeçildi:** gemi kaydının durumudur. Bir kaydın herhangi bir sürümünü yazan, değiştiren veya gönderen kişi onu doğrulayamaz.
- **Toplam bilinmiyor:** bir miktar eksik veya itirazlıdır ya da birimler farklıdır. Bilinmeyen asla sıfır sayılmaz.

## Yapamazsınız / dikkat
- Liste sertifikaları yalnız beyan edilen ad, tür ve dayanaktaki sözcüklerle bulur. Bu sözcükleri içermeyen sertifika, sertifika kaydı sayfasındadır.
- Gemi güvenlik planının içeriği burada hiç gösterilmez. Güvenlik kayıtları yalnız kendi panelinde ve güvenlik belgesi yetkisi olan kişilere gösterilir.
- Sertifika alanları beyan edilen değerlerdir. Gelecekteki bir tarih, sertifikanın geçerli olduğunu kanıtlamaz.
- **Gemi kayıtları** paneli dışında sayfa yalnız okur. Hiçbir şey yetki vermez.
- Elektronik kayıt defteri bir şirket kaydıdır. Şirket kabulü kendi belgesi olarak kaydetmedikçe ve başka bir kişi doğrulamadıkça sayfa "Bayrak Devleti kabulü kaydedilmedi" gösterir; sayfa hiçbir zaman Bayrak Devleti onayı iddia etmez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
