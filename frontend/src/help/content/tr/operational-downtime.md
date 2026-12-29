---
key: operational-downtime
title: Operasyonel duruşlar
roles: [Master, Chief Engineer, Technical Superintendent, DPA]
permissions: [operations.downtime.read, operations.downtime.write, operations.downtime.review]
related: [defects, work-order-center, engine-daily-log, today]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, bir geminin **beyan edilen operasyon kesintilerini** (duruşlarını) kaynak bağlantısıyla birlikte kaydeder. Cevapladığı soru şudur: "Bu gemide hangi kesinti, ne zaman, hangi nedenle ve hangi arıza veya iş emrine bağlı olarak beyan edildi; incelemesi ve kapanışı nerede?" Sayfa kira kaybı hakkı, güvenli hizmet veya emniyet serbest bırakması belirlemez.

## Kim kullanır
- **Chief Engineer / Technical Superintendent:** teknik arıza veya bakım kaynaklı duruşu kaydetmek ve arıza ya da iş emri geçmişine bağlamak için (13.03 §5).
- **Master:** duruşun operasyon etkisini izlemek ve atanmışsa incelemek için (13.03 §2).
- **Atanmış inceleyici (Master, Birinci Zabit, Başmühendis, Filo Müdürü, DPA):** duruşu doğrulamak, düzeltmeye iade etmek veya kapatmak için.

## Başlamadan önce
- **Başka bir kayda bağlanan alanlar** (sefer, arıza, iş emri, olay, talep kanıtı) listeden adıyla seçilir. O modülün okuma yetkisi gerekir; yoksa form bunu söyler ve alan Bilinmiyor kalabilir.
- Üst bağlam çubuğunda **doğru şirketin** seçili olduğunu doğrulayın; sayfa yalnız yetki alanınızdaki gemileri listeler.
- Okumak için duruş okuma, taslak açmak için yazma yetkisi gerekir. İnceleme işlemleri için ayrıca inceleme yetkisi ve bu gemi için güncel bir görev ataması gerekir.
- Bağlı bir duruş açmak için arıza veya iş emri sayfasındaki **Bağlı duruş taslağı aç** düğmesini kullanabilirsiniz.

## Adım adım
1. Sayfa, görebildiğiniz tüm gemilerin kesinti kayıtlarını listeler; tek gemi için listenin üstündeki **Gemi** alanını kullanın. Bir satır kaydı okunur hâlde açar, **Düzenle** yalnız açık taslakta görünür. **Kaydı iptal et** (gerekçeyle) yalnız hiç doğrulanmamış, talep kanıtı olmayan açık taslakta çıkar. Kullanımdaki başka bir kaydın bağlı olduğu kayıt iptal edilemez; önce oradaki bağlantıyı kaldırın.
2. Listeyi arama alanı ve sütun filtreleriyle daraltın.
3. Yeni kayıt için **Yeni** düğmesine basın ve sorulursa gemiyi seçin.
4. Bildiğiniz değerleri alanlara yazın. Boş bırakılan alan girilmemiş sayılır. Zorunlu bir alanın değerini bilmiyorsanız alanın yanındaki **Bilinmiyor** kutusunu işaretleyin.
5. "Kesinti başlangıcı" ve "Kesinti bitişi" alanlarında tarihi ve saati yerel saatinizle seçin; saat dilimi alanın altında yazar. Daha önce saniyeli veya başka bir saat farkıyla kaydedilmiş bir değer, alanın yanında kaydedildiği gibi gösterilir ve siz yeni bir saat seçene kadar öyle kalır.
6. **Taslağı kaydet** düğmesine basın. Eksik taslak kaydedilebilir.
7. Taslakta kaydedilmemiş değişiklik varken **Duruş inceleme ve kapanışı** düğmeleri bekler ve "Önce taslağı kaydedin" yazar. **Duruş inceleme ve kapanışı** bölümünde gerekirse **Kanıt seç** ile talep kanıtı bağlayın ve **İncelemeye gönder** düğmesine basın.
8. Atanmış inceleyici iseniz "Atama" seçip **Doğrula**, **Düzeltmeye iade et** veya **Kapat** işlemini yapın. Doğrulanmış kayıt da iade edilebilir; örneğin seferi sonradan iptal edildiyse. Kayıt düzeltilir, yeniden gönderilir ve yeniden doğrulanır.
9. **Değişmez taslak geçmişi** bölümünde önceki sürümleri inceleyin.

## Durumlar ne anlama gelir
- **Taslak / İnceleme gerekli:** kayıtlı içerik değerlendirilmemiştir. Nedenleri "Taslak neden değerlendirilmemiş durumda?" bölümünde görünür.
- **Gönderilmedi / Açık / İncelemede:** kaydın yaşam döngüsü durumu.
- **Doğrulandı (insan):** kaydı yazan kişiden farklı, atanmış bir kişi doğruladı. Tamamlandı ≠ Doğrulandı (13.03 §1).
- **Kapatıldı:** duruş kapatıldı. Doğrulanmış kapanış emniyet serbest bırakması değildir.
- **Bilinmiyor:** değer beyan edilmedi veya belirlenemedi. Bilinmiyor; "Hayır" ya da "Uygulanmaz" anlamına gelmez.
- **Kira kaybı (Loss of Hire) adayı:** Evet veya Hayır, bir kişinin kayda yazdığı beyandır. Beyan yoksa sistem yalnız inceleme gerektiğini gösterir. Hak veya tutar belirtmez.
- **Süre:** kayıtlı aralığın saat ve dakika olarak süresidir; değerlendirilmemiş mühendislik gözlemidir; beyan edilen dakikanın yerine geçmez.

## Yapamazsınız / dikkat
- Duruşu kaydeden kişi onu doğrulayamaz ve kapatamaz; bunu başka bir atanmış kişi yapmalıdır.
- Eksik zorunlu bilgi varken incelemeye gönderme, doğrulama ve kapatma yapılamaz.
- Talep kanıtı bağlamak doğrulama değildir.
- Olay olarak yalnız adıyla gönderilmiş emniyet bildirimleri bağlanabilir. Gizli bildirimler hiç sunulmaz.
- Sahip kaynaktan (arıza, iş emri) açıklama, zaman veya kapanış kararı taslağa kopyalanmaz; yalnız kesin sürüm bağlantısı tutulur.
- Çevrimdışıyken güncel kaynaklar okunamaz ve çevrimdışı depolama yoktur; girdiler yalnız açık sayfada kalır.

## Sorun olursa
- **Bağlı kayda erişiminiz yok:** ileti alanın adıyla başlar. O bağlantıyı yeniden seçin; taslağın geri kalanı korunur.
- **Kayıt sonucu bilinmiyor:** özgün komut korunur. Aynı hesapla "Aynı operasyon kesintisi komutunu tekrar dene" düğmesini kullanın.
- **Kayıtlı taslak değişti:** başka biri kaydı değiştirmiş. Girdileriniz korunur; "Güncel taslağı oku" ile yeniden okuyun veya bırakın.
- **Kayıtlar veya güncel erişim kullanılamıyor:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Kaynak değişmiş:** yeni taslak için sahip kaynağın güncel sürümünü kullanın.
- **Komut kabul edilmedi:** ekran görüntüsü, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
