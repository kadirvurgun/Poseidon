---
key: port-activity-sof
title: Liman faaliyeti ve SOF
roles: [Master, Chief Engineer]
permissions: [operations.port.read, operations.port.write, operations.port.finalize]
related: [noon-report, deck-daily-log, fuel-bunker-log, today]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Liman faaliyeti ve SOF sayfası, seçili geminin **liman olaylarını** kanıt referanslarıyla operasyonel kayıt olarak tutar ve atanmış bir kişinin **Statement of Facts (SOF)** belgesini içsel olarak kesinleştirmesini sağlar. Cevapladığı soru şudur: "Hangi liman olaylarını, hangi UTC sırası ve aralığıyla, hangi yük, su çekimi, kılavuz, römorkör, gecikme ve protesto referanslarıyla beyan ettik ve atanmış bir kişi bu SOF sürümünü kesinleştirdi mi?" Sayfa imza, laytime veya demuraj üretmez; kayıtlı olaylar talimat veya onaylı planlama aralığı değildir.

## Kim kullanır
- **Kaptan (Master):** varış ve liman faaliyetini kanıtlı operasyonel kayıt olarak tutmak ve SOF'u kesinleştirmek için (13.03 §2).
- **Birinci Zabit / Başmühendis:** liman olaylarını kaydetmek ve geçerli atamayla SOF'u kesinleştirmek için.

## Başlamadan önce
- **Başka bir kayda bağlanan alanlar** (sefer, liman, liman uğrağı, protesto mektubu, kanıt) listeden adıyla seçilir. O modülün okuma yetkisi gerekir; yoksa form bunu söyler ve alan Bilinmiyor kalabilir.
- Liman, şirketin **Liman listesi** kaydından gelir (**Parametreler ve sistem tanımları**, **Şirket kuralları** sekmesi). Listeyi ikinci bir kişi onaylar.
- Liman uğrağı **Sefer merkezi** sayfasında girilir. Önce seferi ve limanı seçin; yalnız onların uğrakları sunulur.
- Gemi seçili değilse sayfa **görebildiğiniz tüm gemilerin** kayıtlarıyla, **Gemi** sütunu ve filtresiyle açılır; bir satırı açmak o geminin kaydına gider. **Yeni**, kaydın hangi gemi için olduğunu sorar (yalnız yazabildiğiniz gemiler). Liste beyan edilen değerleri girildiği gibi gösterir, asla doğrulanmış olarak göstermez.
- Okumak için `operations.port.read`, taslak kaydetmek için `operations.port.write` ve bu gemide düzenleme hakkı gerekir.
- Kesinleştirmek için `operations.port.write`, bu gemide düzenleme hakkı ve `operations.port.finalize` ile birlikte bu gemi için geçerli bir kesinleştirme ataması (Kaptan, Birinci Zabit veya Başmühendis) gerekir.

## Adım adım
1. Tüm gemiler listesinde bir satır seçin veya **Gemi** ile filtreleyin. **Kayıtlı liman olay çizelgesi** dönen olayları sunucunun UTC sırasıyla listeler. Arama ve sütun filtreleri listeyi daraltır.
2. Bir gemi seçiliyken listenin altındaki **Statement of Facts zaman çizelgesi** bölümünü okuyun: her olay **Kayıtlı aralık**, **Gecikme nedeni** ve **Açıklamalar** ile gösterilir.
3. **Yeni** düğmesine basın. Kayıtlı bir taslağı değiştirmek için kaydı açıp **Düzenle** düğmesini kullanın. **Liman uğrağı bağlamı**, **Kayıtlı faaliyet ve zaman**, **Yük ve su çekimi beyanları** ve **Destek, istisnalar ve kanıt** gruplarını doldurun. Olay zamanları Z veya açık UTC farkı içermelidir. **Kaydı iptal et** (gerekçeyle) yalnız kayıt için kesinleşmiş olaylar çizelgesi yokken çıkar; kayıt iptal edilmiş olarak görünür kalır. Kullanımdaki başka bir kaydın bağlı olduğu kayıt iptal edilemez; önce oradaki bağlantıyı kaldırın.
4. **Doğrulanmamış taslağı kaydet** düğmesine basın. Her kayıt **Kayıtlı sürüm geçmişi** altına yeni sürüm ekler.
5. Kayıtlı kayıtta **Statement of Facts kesinleştirme** bölümünü açın. **Eksik zorunlu bilgiler** görünüyorsa önce bu alanları tamamlayın.
6. **Atama** seçin ve **SOF’u kesinleştir** düğmesine basın. Sistem kimin, ne zaman, hangi görevle ve hangi gerekçeyle kesinleştirdiğini kaydeder.

## Durumlar ne anlama gelir
- **TASLAK:** SOF kesinleştirilmemiştir.
- **KESİN (içsel):** atanmış bir kişi bu sürümü kesinleştirmiştir. İçseldir: imza ya da dış mutabakat değildir.
- **İmza kaydedilmedi:** her zaman görünür; bu sayfada imza yoktur.
- **KESİN sonrası değiştirildi: yeni inceleme ve kesinleştirme gerekir.:** kayıt kesinleştirmeden sonra yeniden kaydedildi ve TASLAK durumuna döndü.
- **Eksik zorunlu bilgiler:** sefer, liman, liman uğrağı, faaliyet türü veya başlangıç zamanı eksik ya da Bilinmiyor. Kesin SOF için Bilinmiyor yeterli değildir.
- **İnceleme gerekli / Doğrulanmamış taslak kaydı:** liman olayları beyandır; hiçbir şey doğrulanmamıştır.
- **Taslak (sonlandırılmadı) / Nihai (dahili; imza değildir):** kayıt özetinde bu sürüm için sunucunun kaydettiği SOF durumu. Nihai yalnız kaydedilmiş bir insan kesinleştirmesinden gelir.

## Yapamazsınız / dikkat
- Sistem SOF'u kesinleştirmez. Kesinleştirme, atanmış Kaptan, Birinci Zabit veya Başmühendisin insan eylemidir (13.03 §2).
- Zorunlu bilgi eksikken veya atama yokken SOF’u kesinleştir düğmesi kapalı kalır.
- Geri çekilmiş liman uğrağı veya iptal edilmiş sefer kesinleştirilemez. Seferin daha yeni bir revizyonu engel değildir. Başka sefer veya liman seçilirse seçili liman uğrağı boşalır.
- Kesinleştirme imza, dış mutabakat, laytime veya demuraj değildir.
- Sayfa altbilgisi şunu belirtir: "SOF sonlandırması, atanmış Kaptan, Birinci Zabit veya Başmühendis tarafından sonlandırma panelinde kaydedilen dahili bir insan eylemidir. İmza, operasyonel/hukuki onay ve çevrimdışı kayıt kullanılamıyor."
- Taslak kaydı ve kesinleştirme güncel çevrimiçi oturum gerektirir; bu sayfada çevrimdışı kayıt yoktur.

## Sorun olursa
- **Bağlı kayda erişiminiz yok:** ileti alanın adıyla başlar. O bağlantıyı yeniden seçin; taslağın geri kalanı korunur.
- **"Bu gemi için geçerli kesinleştirme ataması yok.":** rolünüzü ve gemi bağlamınızı kiracı yöneticinizle kontrol edin (13.03 §10).
- **"Sonuç bilinmiyor: yeniden deneme aynı komutu bir kez gönderir.":** yeni kesinleştirme başlatmayın, **Yeniden dene** düğmesini kullanın.
- **"Komut kabul edilmedi":** gösterilen kodu okuyun, **Güncel kayıtlı kaydı oku** ile kaydı yenileyip tekrar deneyin.
- **"Kayıtlı kaynak değişti.":** yeniden kaydetmeden önce açıkça yenileyin veya bırakın.

## İlgili sayfalar
