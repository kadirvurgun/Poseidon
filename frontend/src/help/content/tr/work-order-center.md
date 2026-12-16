---
key: work-order-center
title: İş emirleri
roles: [Chief Engineer, Technical Superintendent, Crew / OOW / Engineer]
permissions: [workorder.read, equipment.read, maintenance.read, workorder.write, workorder.release, workorder.execute, workorder.verify, workorder.close]
related: [pms-command-center, defects, critical-spares, service-engineer-report, operational-downtime, offline-conflict-center]
screenshots: [1]
reviewed: false
---
## Bu sayfa ne işe yarar
İş emri merkezi, seçili geminin **taslak iş emirlerini ve uygulama beyanlarını** tutar. Cevapladığı soru şudur: "Bu gemide hangi iş emirleri var, hangisi yayımlandı, uygulandı, kanıtı gönderildi ve bir insan tarafından doğrulandı mı?" Her kayıtlı sürüm değişmez geçmişte saklanır. Doğrulama ve kapanış; hizmete dönüş, izin veya risk onayı değildir.

## Kim kullanır
- **Chief Engineer / Technical Superintendent:** planlı ve plansız iş emirlerini açmak, yayımlamak, doğrulamak ve kapatmak için (13.03 §5).
- **Mühendis / mürettebat:** kendisine verilen işi başlatmak, okuma, yedek parça, fotoğraf ve doküman kanıtını kaydedip göndermek için (13.03 §6).

## Başlamadan önce
- Okumak için `workorder.read`, `equipment.read` ve `maintenance.read` gerekir. Taslak için `workorder.write`, yayım için `workorder.release`, uygulama için `workorder.execute`, doğrulama için `workorder.verify`, kapanış için `workorder.close` gerekir.
- Yayım, doğrulama ve kapanış oturum açmış bir insan kullanıcı ister.
- **Gemi veya römorkör seçin** listesinden doğru aracı seçin.

## Adım adım
1. Sayfa, görebildiğiniz tüm gemilerin kayıtlarını listeler; tek gemi için listenin üstündeki **Gemi** alanını kullanın. Bir satır ya da **Görüntüle** kaydı okunur hâlde açar.
2. Yeni iş için **Yeni** düğmesine basın, sorulursa gemiyi seçin, alanları doldurun ve **Değerlendirilmemiş taslağı kaydet** ile kaydedin. Eksik taslak kaydedilebilir. Ekipman, iş, **Atanan kişi**, fotoğraf kanıtı ve doküman kanıtını adıyla seçin. İş emri türü, öncelik (P1–P4) ve kritiklik kaynaktaki listeden gelir. Kişi listesinde bugün gemiye atanmış mürettebat bulunur. **Kaydı iptal et** (gerekçeyle) yalnız hiç serbest bırakılmamış, yapılmış iş veya kanıt içermeyen taslakta çıkar; kayıt iptal edilmiş olarak görünür kalır. Kullanımdaki başka bir kaydın bağlı olduğu kayıt iptal edilemez; önce oradaki bağlantıyı kaldırın.
3. **Uygulama ve kanıt** bölümünde yayım yetkiniz varsa **Zorunlu kanıt politikası** altında **Zorunlu kanıtı belirle** seçip kanıt türlerini işaretleyin ve **İş emrini yayımla** düğmesine basın. Belirlemeden yayımlarsanız, yayım yetkili biri **Zorunlu kanıtı değiştir** → **Zorunlu kanıtı kaydet** adımını kullanana kadar doğrulama engelli kalır.
4. Uygulayıcı **İşe başla** ile işi başlatır. **Okumalar**, **Kullanılan yedek parçalar**, **Fotoğraf ve doküman kanıtı**, **Yapılan iş** ve **Bulgular** alanlarını doldurup **Kanıtı kaydet**, sonra **Kanıtı gönder** düğmesine basar.
5. İşi uygulamamış yetkili doğrulayıcı kanıtı inceler. **Doğrulamayı kaydet** ile doğrular veya bir **İade nedeni** seçip **Uygulayıcıya iade et** ile geri gönderir.
6. Doğrulanmış iş emri için yetkili kişi **Kapanışı kaydet** düğmesine basar.
7. Geçmiş sürümleri **Değişmez iş emri geçmişi** bölümünde görün. Duruş kaydı gerekirse **Bağlı duruş taslağı aç** bağlantısını kullanın.

## Durumlar ne anlama gelir
- **Uygulama için yayımlanmadı / Yayımlandı / Devam ediyor:** iş henüz yayımlanmadı, yayımlandı veya uygulanıyor.
- **Kanıt gönderildi:** uygulayıcı işi ve kanıtı beyan etti. Bu, doğrulandı demek değildir.
- **Doğrulandı (insan kaydı):** işi uygulamamış yetkili bir doğrulayıcı kaydetti. **Kapatıldı (insan kaydı)** ayrı bir adımdır.
- **Zorunlu kanıt eksik / Mevcut, insan doğrulaması bekliyor / Bir insan tarafından doğrulandı:** zorunlu kanıt kapısının durumu.
- **İnceleme gerekli: politika yapılandırılmadı:** zorunlu kanıt belirlenmedi. Yapılandırılmamış, hiçbir şey gerekmediği anlamına gelmez; doğrulama engelli kalır.
- **Doğrulayıcı tarafından iade edildi:** iş, yazan nedenle uygulayıcıya döndü.

## Yapamazsınız / dikkat
- İşi siz uyguladıysanız doğrulayamaz veya kapatamazsınız. Sayfa bunu "Bu işi siz uyguladınız; doğrulayamaz veya kapatamazsınız." diye belirtir.
- İş emrinin bakım planı varsa ekipman, planın ekipmanı olmalıdır. Plan bir iş belirtiyorsa iş de aynı olmalıdır. Farklı olan reddedilir.
- İşi kimin yaptığı ve doğruladığı yürütme kaydından gelir ve rolüyle gösterilir. Ürün çalışma izni tutmaz: izin **Bilinmiyor** kalır. Bağlı risk değerlendirmesi olmaması, gerekmediği anlamına gelmez.
- Bir kişiyi atamak o kişiye yetki vermez. Kişinin ayrıca uygulama yetkisi olmalıdır.
- Kanıt gönderildi, Doğrulandı ve Kapatıldı ayrı insan kayıtlarıdır. Sayfa bir ekipmanı hizmete hazır ilan etmez.
- "Kayıtlı iş emri kaynağı" özeti kayıtlı taslak alanlarını anlatır ve şunu belirtir: "Serbest bırakma, kanıt kaydı, bağımsız doğrulama ve kapanış yürütme panelinde kaydedilir. Sunulan kanıt yalnızca bağımsız insan doğrulamasıyla kabul edilir, işi yapan kişi tarafından asla; ayrı bir kanıt kabul adımı yoktur ve doğrulama hizmete dönüş kararı değildir." Bu işlemler **Uygulama ve kanıt** bölümünde yapılır.
- Okuma değerleri beyan edildiği gibi saklanır; birim dönüşümü veya eşik uygulanmaz.
- Çevrimdışı kanıt kuyruğu yalnız onaylı çevrimdışı politika varsa ve iş devam ederken kullanılır. Çakışmalar otomatik birleştirilmez; **Çakışma merkezini aç** ile insan karar verir.

## Sorun olursa
- **Bağlı kayda erişiminiz yok:** ileti alanın adıyla başlar. O bağlantıyı yeniden seçin; taslağın geri kalanı korunur.
- **Kayıt değişti veya bu işlem mevcut durumda izinli değil:** **Yeniden yükle** ile güncel kaydı okuyun ve tekrar deneyin.
- **Sonuç bilinmiyor:** **Aynı komutu yeniden dene** aynı komutu gönderir; yeni kayıt oluşturmaz.
- **Yetki veya insan otoritesi eksik:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Zorunlu kanıt kapısı bu işlemi reddetti:** eksik kanıt türlerini tamamlayın. Kayıt doğrulanamıyorsa kanıtı ve kaynağını doğrulayıcıyla kontrol edin (13.03 §10).

## İlgili sayfalar
