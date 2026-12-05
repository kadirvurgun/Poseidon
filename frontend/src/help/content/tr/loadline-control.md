---
key: loadline-control
title: Yükleme sınırı kayıtları
roles: [Master, Regulatory / Assurance]
permissions: [certificate.read, operations.port.read, operations.record.read, operations.record.write, operations.record.verify]
related: [certificate-command-center, port-activity-sof, departure-signoff, pre-survey-checklist]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, bir geminin yükleme sınırı sertifikalarını ve liman kayıtlarına yazılan draftları gösterir.

Bu sayfadaki **Gemi kayıtları** paneli yükleme sınırı, fribord ve kapatma donanımı kontrolleri içerir. Her kayıt, gemi için tutulan bir şirket kaydıdır.

## Kim kullanır
- **Master:** kayıtlı son draftları sertifikayla yan yana görmek için.
- **Regulatory / Assurance:** dosyası veya tarihi olmayan sertifikaları bulmak için.

## Başlamadan önce
- Sertifika okuma yetkisi (`certificate.read`) gerekir.
- Draftlar için liman kaydı okuma yetkisi (`operations.port.read`) gerekir.
- Sayfa yalnız, sahibi olan modülde zaten okuyabildiğiniz kayıtları gösterir.
- Gemi kayıtlarını okumak için `operations.record.read`, yazmak için `operations.record.write`, doğrulamak için `operations.record.verify` yetkisi gerekir.

## Adım adım
1. Sayfayı açın ve bir gemi seçin.
2. **Yükleme sınırını anan sertifikalar** bölümünde tarihlere ve dosyaya bakın.
3. **Liman kayıtlarındaki draftlar** bölümünde kaydın zamanına ve değerlere bakın.
4. Karar vermeden önce gerçek draftları gemide okuyun.
5. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
6. **Gemi kayıtları** panelinde kayıt türünü seçin, bir taslak yazın (her alan değeriyle bilinir, gerekçesiyle bilinmiyor olarak işaretlenir ya da cevapsız kalır), gönderin ve başka bir kişinin doğrulamasını bekleyin. Düzeltme yeni bir sürümdür; eski metin geçmişte okunabilir kalır.

## Durumlar ne anlama gelir
- **Beyan edildi:** değeri bir kişi yazmıştır. Güncel ölçüm değildir.
- **İnsan doğrulaması:** bir kişinin beyan edilen alanlar için kaydettiği sonuçtur. Bayrak veya klas onayı değildir.
- **Sertifika dosyası bağlanmamış:** kaydın belgesi yoktur. Eklemek için sertifika merkezini açın.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.
- **Taslak / Gönderildi / İade edildi / Doğrulandı / Sonuçsuz / Geri çekme istendi / Geri çekildi / Vazgeçildi:** gemi kaydının durumudur. Bir kaydın herhangi bir sürümünü yazan, değiştiren veya gönderen kişi onu doğrulayamaz.
- **Toplam bilinmiyor:** bir miktar eksik veya itirazlıdır ya da birimler farklıdır. Bilinmeyen asla sıfır sayılmaz.
- **Hazır değil, Hazır, Bilinmiyor (yükleme sınırı sonucu):** yürürlükteki doğrulanmış sürüm için gösterilir. Kaydedilen markanın su çekiminin üzerindeki bir su çekimi Hazır değil verir. Yaz markası yaz su çekimiyle karşılaştırılır; diğer her marka (kış, tropik, tatlı su) kendi mevsimsel su çekimiyle karşılaştırılır ve bu su çekimi yoksa sonuç Bilinmiyor olur. Hazır için tüm okumalar ve şirketin onaylı yükleme sınırı karşılaştırma yöntemleri listesinden seçilen bir yöntem gerekir; yöntem kayıt doğrulandığında da şimdi de geçerli listede olmalıdır, bu nedenle sonradan geri çekilen veya değiştirilen bir yöntem Bilinmiyor verir. Kaydın bir düzeltmesi açıkken veya geri çekilmesi istenmişken güncel kullanım beklemededir: sonuç Bilinmiyor olur ve yürürlükteki doğrulanmış sürüm kendi başlığı altında okunabilir kalır. Ortalama su çekimi, yoğunluk düzeltmesi veya stabilite hesaplanmaz.

## Yapamazsınız / dikkat
- Sayfa draftı yükleme sınırıyla karşılaştırmaz ve kalkışa izin vermez. Karar Master'a aittir.
- Üründe yükleme markası, fribord veya kapatma donanımı kaydı yoktur.
- **Gemi kayıtları** paneli dışında sayfa yalnız okur. Hiçbir şey yetki vermez.
- Elektronik kayıt defteri bir şirket kaydıdır. Şirket kabulü kendi belgesi olarak kaydetmedikçe ve başka bir kişi doğrulamadıkça sayfa "Bayrak Devleti kabulü kaydedilmedi" gösterir; sayfa hiçbir zaman Bayrak Devleti onayı iddia etmez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
