---
key: ptw-center
title: İş izinleri
roles: [Master, Tug Master, Chief Engineer, DPA / HSEQ]
permissions: [hse.ptw.read, hse.ptw.write, hse.ptw.approve, hse.ptw.isolation.verify, hse.ptw.gas.record, hse.ptw.close, hse.simops.create, hse.simops.update, hse.simops.submit, hse.simops.review.approve, hse.simops.review.return, hse.simops.review.reject, hse.simops.revise, hse.simops.withdraw]
related: [high-risk-work, risk-assessment, tenant-configuration]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
İş izinleri sayfası sıcak iş, kapalı alana giriş, yüksekte çalışma, elektrik ve kaldırma gibi işlerin izinlerini tek sicilde tutar (50.01 Rev3 N19-N39). Her izin şu adımlardan geçer: **Başvuru**, **Tehlike ve kontrol**, **İzolasyon**, **Gaz ölçümü**, **Onay**, **Kapanış**. Sayfa kişilerin beyan ve kararlarını kaydeder; ISM/SOLAS bağlamında bilgi amaçlıdır ve yasal izin yetkisi vermez.

## Kim kullanır
- **Master, Tug Master ve Chief Engineer:** izin başvurusunu hazırlar, ekibi seçer, tehlike ve kontrolleri teyit eder.
- **Onay yetkisi olan kişi:** ön koşulları inceler, izni onaylar, geri gönderir veya reddeder. Başvuruyu yazan, gönderen veya ekipte olan kişi onaylayamaz.
- **Gaz ölçüm yetkisi olan kişi:** gaz değerlerini, cihazı ve kalibrasyon tarihini kaydeder.
- **DPA / HSEQ:** filo genelinde izinlerin aşamasını izler.
- **SIMOPS koordinatörü (ayrı yetki):** çakışan izinlerin SIMOPS incelemesini onaylar, iade eder veya reddeder. İncelemeyi hazırlayan ya da kapsadığı izinlerden birini yazan veya altında çalışan kişi karar veremez.

## Başlamadan önce
- İş türü listesi ve gaz eşikleri şirketin kendi kurallarıdır. Yönetici bunları **Parametreler** sayfasında girer, başka bir kişi onaylar. Onaylanmadıkça ilgili kontrol **Bilinmiyor** kalır.
- İşin onaylı ve güncel bir risk değerlendirmesi olmalıdır. Risk onayı izin değildir.
- Çevrimdışıyken hiçbir şey gönderilmez.

## Adım adım
1. Sayfa, görebildiğiniz tüm gemilerin izinlerini listeler. Listenin üstündeki **Gemi**, **İş türü** ve **Aşama** ile daraltın. Bir satır ya da **Görüntüle** izni açar.
2. **Yeni** ile başvuruyu açın, sorulursa gemiyi seçin; iş türünü, yeri, planlanan süreyi, ekibi ve risk değerlendirmesini girin, izolasyon ve gaz ölçümü gerekip gerekmediğini cevaplayın. **Taslağı kaydet** her zaman çalışır. **Düzenle** yalnız taslakta veya geri gönderilen izinde görünür. Verilmiş, etkin veya kapalı izin kilitlidir.
3. **Tehlike ve kontrol** adımında **Risk değerlendirmesinden al** ile tehlikeleri alın ve her zorunlu kontrolün sahada uygulanıp uygulanmadığını işaretleyin.
4. **İzolasyon** adımında her noktayı ekleyin; bir kişi **Uygula**, başka bir kişi **Doğrula** der.
5. **Gaz ölçümü** adımında O₂, LEL, H₂S ve CO değerlerini, ölçüm zamanını, ölçüm noktasını, cihazı ve kalibrasyon tarihini kaydedin.
6. **Başvuru** adımında **Gönder** ile izni onaya gönderin. Başvuruda kaydedilmemiş değişiklik varken **Gönder** bekler ve "Önce taslağı kaydedin" yazar; hiçbir şey kendiliğinden kaydedilmez. **Onay** adımında ön koşul listesi görünür; hepsi **Uygun** olduğunda onay düğmesi açılır.
   Geminin başka açık izinleri aynı süreyle çakışıyorsa **Onay** adımında listelenir (ekipman kaydında tam eşleşme önce gelir). **SIMOPS incelemesi aç** ile koordinatörü, iletişimi, ortak kontrolleri ve her çakışan izin için bir önlemi girip gönderin; bağımsız bir SIMOPS koordinatörü karar verir. Çakışan izinler sonradan değişirse onay **Yeniden inceleme gerekli** olur; incelemeyi revize edin.
7. İş başlarken **İşi başlat**, gerekirse **Askıya al** ve **Devam ettir** kullanılır. İş bitince **Sahayı teslim et**, izolasyonları kaldırın ve başka bir kişi **İzni kapat** der.

## Durumlar ne anlama gelir
- **Taslak / Gönderildi / Geri gönderildi / Reddedildi / Onaylandı, aktif değil / Aktif / Askıda / Saha teslim edildi / Kapandı / İptal edildi:** iznin kayıtlı iş akışı durumu.
- **Şu an geçerli:** aktif iznin bütün güncel ön koşulları sağlanıyor. Yalnız bu durum yeşil görünür.
- **İnceleme gerekli:** aktif izinde bir ön koşul artık sağlanmıyor (örneğin eşik dışı veya eski gaz ölçümü).
- **Yürürlükte değil / Süresi doldu / Askıda:** izin çalışma için kullanılamaz.
- **Uygun / Eksik / Bilinmiyor / Engelli:** onay ön koşullarının durumu. **Bilinmiyor** asla uygun sayılmaz.

## Yapamazsınız / dikkat
- Sistem bir izni kendiliğinden onaylamaz, etkinleştirmez veya devam ettirmez; kararı her zaman bir kişi verir.
- Kendi uyguladığınız izolasyonu doğrulayamaz, kendi teslim ettiğiniz izni kapatamazsınız.
- İzni kapatmak izolasyonu kaldırmaz; noktalar **İzolasyon** adımında ayrıca kaldırılır.
- Eşik dışındaki bir gaz ölçümü izni onaylanamaz hale getirir ve aktif izni **İnceleme gerekli** yapar.

## Sorun olursa
- **Ön koşulların hepsi uygun değil.** Onay adımındaki listeyi okuyun; eksik maddeyi ilgili adımda tamamlayın.
- **Bu izni bu arada başka biri değiştirdi.** **Yeniden yükle** düğmesine basın.
- İş türü veya gaz eşiği **Bilinmiyor** ise şirket kuralının onaylanması için yöneticinize başvurun.

## İlgili sayfalar
