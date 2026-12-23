---
key: fuel-bunker-log
title: Yakıt, ikmal ve ROB
roles: [Chief Engineer, Master]
permissions: [operations.fuel.read, operations.fuel.write]
related: [noon-report, engine-daily-log, port-activity-sof, operational-downtime]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Yakıt, ikmal ve ROB sayfası, seçili geminin **yakıt ve ikmal beyanlarını** kaynak geçmişiyle birlikte doğrulanmamış taslak olarak tutar. Cevapladığı soru şudur: "Ne kadar yakıt alındı veya tüketildi, önceki ve sonraki ROB için ne beyan ettik, hangi BDN, tedarikçi, numune ve tank referansları buna ait ve beyan edilen ROB zinciri bir kayıttan diğerine sürüyor mu?" Sayfa miktarları düzeltmez, emisyon hesaplamaz, uyum veya doğrulama oluşturmaz.

## Kim kullanır
- **Başmühendis / makine zabitleri:** ikmal, tüketim ve ROB beyanlarını kanıt referanslarıyla kaydetmek için (13.03 §5).
- **Kaptan (Master):** yakıt beyanlarını kaptan incelemeli öğle özetleriyle yan yana izlemek için (13.03 §2).

## Başlamadan önce
- **Başka bir kayda bağlanan alanlar** (sefer, tedarikçi, ikmal limanı, tank, kanıt) listeden adıyla seçilir. O modülün okuma yetkisi gerekir; yoksa form bunu söyler ve alan Bilinmiyor kalabilir.
- Tedarikçi ve liman, şirketin **Tedarikçi listesi** ve **Liman listesi** kayıtlarından gelir (**Parametreler ve sistem tanımları**, **Şirket kuralları** sekmesi). Listeleri ikinci bir kişi onaylar. Tank, geminin ekipman kaydıdır.
- Gemi seçili değilse sayfa **görebildiğiniz tüm gemilerin** kayıtlarıyla, **Gemi** sütunu ve filtresiyle açılır; bir satırı açmak o geminin kaydına gider. **Yeni**, kaydın hangi gemi için olduğunu sorar (yalnız yazabildiğiniz gemiler). Liste beyan edilen değerleri girildiği gibi gösterir, asla doğrulanmış olarak göstermez.
- Okumak için `operations.fuel.read` gerekir. Oluşturup kaydetmek için `operations.fuel.write` ve bu gemide düzenleme hakkı gerekir.
- Zamanlar tarih, saniye ve Z veya açık UTC farkı içermelidir; saat dilimsiz yerel saat kabul edilmez.

## Adım adım
1. Tüm gemiler listesinde bir satır seçin veya **Gemi** ile filtreleyin. **Yakıt ve ROB kayıtları** dönen kayıtları listeler. Arama ve sütun filtreleri listeyi daraltır.
2. Bir gemi seçiliyken listenin altındaki **ROB süreklilik incelemesi** bölümünü okuyun. Beyan edilen her yakıt türü için dengeyi (önce + alınan − tüketilen − sonra), **Önceki kayıtla süreklilik** ve **İnceleme işaretleri** bilgisini gösterir.
3. **Kaptan incelemeli Noon yakıt ve ROB özetleri** bölümünü bağlam olarak okuyun. Beyan edilen metin olarak gösterilir, deftere kopyalanmaz.
4. **Yeni** düğmesine basın. Kayıtlı bir taslağı değiştirmek için kaydı açıp **Düzenle** düğmesini kullanın. **Kayıt ve ikmal bağlamı**, **Miktar ve ROB beyanları** ve **Yakıt özellikleri ve numune kaydı** gruplarını doldurun. Her alan için beyan edilen değeri, **Eksik** ya da **Bilinmiyor** durumunu kullanın. **Kaydı iptal et** (gerekçeyle) yanlış kaydı ROB dengesinden çıkarır; kayıt iptal edilmiş olarak görünür kalır ve ROB incelemesi kaç iptal edilmiş kaydın dışarıda kaldığını yazar.
5. **Taslağı kaydet** düğmesine basın. Her kayıt **Kayıtlı sürüm geçmişi** altına yeni sürüm ekler.
6. Kayıtlı bir öğle raporu veya makine kaydından başlamak için o sayfadaki **Kayıtlı kaynaktan yakıt kaydı aç** düğmesini kullanın. **Bağlı günlük beyan** burada salt okunur kalır.

## Durumlar ne anlama gelir
- **Taslak beyan / Doğrulanmamış taslak kaydı:** değerleri bir kişi beyan etmiştir; hiçbir şey doğrulanmamıştır.
- **İnceleme gerekli:** her kaydın uyum inceleme durumu; uyum değerlendirilmemiştir.
- **Bekliyor; doğrulama kanıtlanmış değil:** doğrulama inceleme durumu; doğrulama yoktur.
- **Uyumsuzluk saptanmadı:** beyan edilen sayılar birbirini tutuyor. Bu doğrulama değildir.
- **Bilinmiyor:** süreklilik değerlendirilemiyor; örneğin bir değer eksik ya da eski geçmiş değerlendirme penceresinin dışında. Bilinmiyor; "uyumsuzluk yok" ya da "Hazır" anlamına gelmez.
- **Eksik / Bilinmiyor:** sıfırdan ayrıdır.

## Yapamazsınız / dikkat
- İnsan incelemesi, operasyon/hukuk onayı, sonlandırma ve çevrimdışı kayıt bu sayfada kullanılamaz.
- Sistem farkları insan incelemesi için işaretler; hiçbir miktarı düzeltmez ve yakıt uyumuna karar vermez.
- Yalnızca en yeni 100 kayıt değerlendirilir. Süreklilik, kayıt tankını belirtse de tüm tanklar üzerinden yakıt türüne göre denetlenir. Görülen fark veri hatası değil, inceleme sorusudur.
- Birimi çözümlenmemiş öğle veya makine kaydı miktarları alınan, tüketilen veya ROB değerine dönüştürülmez.

## Sorun olursa
- **Bağlı kayda erişiminiz yok:** ileti alanın adıyla başlar. O bağlantıyı yeniden seçin; taslağın geri kalanı korunur.
- **"Kayıtlı kaynak değişti.":** girdileriniz korunur; yeniden kaydetmeden önce açıkça yenileyin veya bırakın.
- **"Sonuç bilinmiyor.":** yeniden yazmayın, **Aynı operasyon komutunu tekrar dene** düğmesini kullanın.
- **"Beyan değerlerini, açık saat farklarını ve güncel kaynak yetkisini kontrol edin.":** işaretli alanı düzeltin veya Eksik ya da Bilinmiyor bırakın.
- **Operasyon kaynağı veya erişimi kullanılamıyor:** **Kaynak okumayı tekrar dene** düğmesini kullanın; erişim reddi sürerse rolünüzü ve gemi bağlamınızı kiracı yöneticinizle kontrol edin (13.03 §10).

## İlgili sayfalar
