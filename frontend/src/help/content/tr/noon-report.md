---
key: noon-report
title: Öğle raporu
roles: [Master, Crew / OOW]
permissions: [daily.noon.read, daily.noon.write, daily.noon.review]
related: [deck-daily-log, engine-daily-log, fuel-bunker-log, port-activity-sof, offline-conflict-center, today]
screenshots: [1]
reviewed: false
---
## Bu sayfa ne işe yarar
Öğle raporu sayfası, seçili geminin **günlük öğle beyanlarını** kayıtlı kaynak sürümüyle birlikte taslak olarak tutar. Cevapladığı soru şudur: "Rapor zamanı, sefer, konum, mesafe, hava, yük, makine saatleri, yakıt ve ROB için ne beyan ettik ve Kaptan bu kesin sürüm için inceleme kaydetti mi?" Kaydedilen taslak doğrulanmamış bir beyandır. Taslak kaydı kaptan veya başmühendis onayı oluşturmaz; sayfa bundan emisyon, yakıt güvencesi veya hazırlık sonucu çıkarmaz.

## Kim kullanır
- **Raporu hazırlayan zabit (Crew / OOW):** doğru gemi ve tarih için öğle taslağını doldurup kaydetmek için (13.03 §6).
- **Kaptan (Master):** kayıtlı raporu incelemek ve bu incelemeyi insan eylemi olarak kaydetmek için (13.03 §2). Öğle raporu incelemesini yalnız Kaptan görevli bir görevlendirme kaydedebilir.

## Başlamadan önce
- **Başka bir kayda bağlanan alanlar** (sefer, limanlar) listeden adıyla seçilir. O modülün okuma yetkisi gerekir; yoksa form bunu söyler ve alan Bilinmiyor kalabilir.
- Sefer **Sefer merkezi** sayfasında girilir.
- Gemi seçmeden açtığınızda sayfa, görebildiğiniz tüm gemilerin öğlen raporlarını gemi sütunu ve filtresiyle bir listede gösterir. Satırlar gemide beyan edilen taslaklardır; kaydedilen inceleme doğrulama değildir. Bir satırı açmak o geminin kaydını açar; **Yeni**, kayıt açabileceğiniz gemiyi sorar.
- Tek gemi görünümü için üst bağlam çubuğunda **doğru şirket ve gemiyi** seçin.
- Okumak için `daily.noon.read` gerekir. Taslak oluşturup kaydetmek için `daily.noon.write` ve bu gemide düzenleme hakkı gerekir; yoksa "Salt okunur erişim. Düzenleme ve kayıt yetkisi verilmemiş." yazar.
- İnceleme kaydetmek için bu gemide düzenleme hakkıyla `daily.noon.write`, `daily.noon.review` ve bu kesin kayıt için geçerli bir Kaptan görevlendirmesi gerekir.

## Adım adım
1. Sayfa, görebildiğiniz tüm gemilerin kayıtlarını listeler; tek gemi için listenin üstündeki **Gemi** alanını kullanın. Liste tarihi, sürümü ve inceleme durumunu gösterir. Bir satır kaydı okunur hâlde açar.
2. **Yeni** ile **Yeni günlük taslak** formunu açın. Kayıtlı bir taslağı değiştirmek için **Düzenle** düğmesini kullanın; **Kayıtlı taslağı düzenle** formu açılır. **Kaydı iptal et** (gerekçeyle) yalnız inceleme kaydedilmemişken çıkar; kayıt iptal edilmiş olarak görünür kalır ve rapor sayılmaz. Kullanımdaki başka bir kaydın bağlı olduğu kayıt iptal edilemez; önce oradaki bağlantıyı kaldırın.
3. Grupları doldurun (**Rapor ve sefer**, **Konum ve faaliyet**, **Hava ve yük**, **Makine, yakıt ve ROB**). Her alan için bir **Bilgi durumu** seçin: **Biliniyor**, **Bilinmiyor** veya **Eksik**. Eksik taslaklar kaydedilebilir.
4. **Taslağı kaydet** düğmesine basın. Sayfa "Taslak kaydedildi. İnsan incelemesi ve operasyon onayı ayrıdır." der. Her kayıt **Kayıtlı sürüm geçmişi** altına yeni bir sürüm ekler.
5. Kayıtlı raporda Kaptan **İnceleme kaydı** bölümünü açar; **Yetkili insan görevlendirmesi**, **İnceleme kaydı türü** ("İncelendi beyanını kaydet (değerlendirilmemiş)" veya "Düzeltme için geri gönderme") seçer, **İnceleme gerekçesi** yazar ve **İnceleme kaydını oluştur** düğmesine basar.
6. Yakıt veya liman olayı kaydı gerekiyorsa **Kayıtlı operasyon kaynağını kullan** bölümünden **Kayıtlı kaynaktan yakıt kaydı aç** veya **Kayıtlı kaynaktan liman olayı aç** düğmesini kullanın. Miktar, birim ve onay kopyalanmaz.

## Durumlar ne anlama gelir
- **Taslak · beyanlar doğrulanmamış / Doğrulanmamış beyan:** değerler bir kişi tarafından beyan edilmiştir; kimse doğrulamamıştır.
- **Biliniyor / Bilinmiyor / Eksik:** alanın bilgi durumu. Bilinmiyor; "Hayır", "Hazır" ya da "Uygulanamaz" anlamına gelmez. Eksik, sıfır değildir.
- **Bekliyor · inceleme kaydedilmemiş:** bu sürüm için insan incelemesi kaydedilmemiştir.
- **İnsan üstverisi kaydedilmiş · değerlendirilmemiş / Kaydedilmiş · değerlendirilmemiş:** gösterilen sürüm için Kaptan inceleme kaydı vardır. İnceleme kaydı doğrulama, gönderim veya kaptan emniyet onayı oluşturmaz.
- **Tarihsel sürüm:** inceleme kaydı eski bir sürüme aittir; güncel kayıtlı taslağın incelemesi değildir.

## Yapamazsınız / dikkat
- Sistem raporu incelemez veya kesinleştirmez. İnceleme kaydı, görevlendirilmiş Kaptanın insan eylemidir (13.03 §2).
- Kaydın herhangi bir revizyonunu yazan kişi onu inceleyemez. Yazara görevlendirme sunulmaz ve sayfa "Bu kayıt revizyonunu siz yazdınız; incelemeyi bağımsız bir inceleyici kaydetmelidir." der; sunucu da böyle bir incelemeyi görev ayrılığı nedeniyle reddeder. Raporu Kaptan yazdıysa da incelemeyi, inceleme yetkisi olan bağımsız bir inceleyici kaydetmelidir.
- Yeni kayıt yeni sürüm oluşturur; önceki inceleme kendi sürümünde kalır. Değişiklikten sonra yeniden inceleme gerekir.
- Serbest metinle yazılan referans yetkili kaynak seçiminin yerini tutmaz; alanı Eksik veya Bilinmiyor bırakın.
- Çevrimdışıyken yalnız açıkça sınıflandırılmış alanlar şifreli kuyruğa alınır. İnceleme, onay ve doğrulama alanları kapsam dışıdır.

## Sorun olursa
- **"Kayıt değişti. Girdileriniz korunuyor.":** başka biri daha yeni sürüm kaydetti. Yeni denemeden önce açıkça bırakıp yeniden yükleyin.
- **"Kayıt sonucu bilinmiyor":** alanlar kilitlidir; yeniden yazmayın, **Kaydedilen aynı komutu tekrar dene** düğmesini kullanın.
- **"Bu kayıt için güncel, kaynakça yetkilendirilmiş insan görevlendirmesi kullanılamıyor.":** rolünüzü ve gemi bağlamınızı kiracı yöneticinizle kontrol edin (13.03 §10).
- **"İnsan tarafından çakışma çözümü gerekli":** çevrimdışı kayıt sunucuyla çakışıyor. **Çakışmayı incele** bölümünü veya Conflict Center'ı açıp açıkça seçin; hiçbir şey otomatik birleşmez (13.03 §10).
- **Günlük kaynakları kullanılamıyor veya erişim reddedildi:** **Kaynakları okumayı tekrar dene** düğmesini kullanın; sürerse zamanı ve adımlarınızı destek ekibine bildirin.

## İlgili sayfalar
