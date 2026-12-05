---
key: tenant-configuration
title: Parametreler ve sistem tanımları
roles: [Tenant Admin]
permissions: [config.read, config.resolve, config.draft, config.approve, config.reject]
related: [user-admin, audit, companies]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa iki soruyu cevaplar: "Hangi alan parametrik?" ve "Sistem tanımları nerede?" Kaynak setindeki 354 tanımın hepsi sahibi olan belge, tür, risk, kapsam ve durumuyla listelenir (54.01 §6). Uygulanmış ve değer alabilen tanımlar için yeni değer önerilir; kararı başka bir kişi verir. Henüz uygulanmamış tanımlar da görünür ama düzenlenemez.

## Kim kullanır
- **Kiracı yöneticisi (Tenant Admin):** parametreleri inceler ve değer önerir.
- **Karar yetkisi olan ikinci kişi:** öneriyi onaylar veya reddeder. Öneren kişi kendi önerisine karar veremez.
- Yalnız okuma yetkisi olan kullanıcılar listeyi ve tarihçeyi görür.

## Başlamadan önce
- Sayfa tenant geneli okuma kapsamı ve parametre okuma yetkisi ister. Etkin değeri görmek, değer önermek, onaylamak ve reddetmek ayrı yetkilerdir.
- Öneri ve karar için tenant geneli yönetim kapsamı gerekir.
- Politika başvurusu türündeki bir değer için sahibinin kayıt, revizyon ve SHA-256 bilgilerini hazırlayın.
- Canlı sunucu bağlantısı gerekir; çevrimdışıyken değişiklik yapılamaz.

## Adım adım
1. **Parametre listesi** sekmesinde anahtarla arayın; **Sahibi**, **Risk**, **Tür** ve **Durum** ile süzüp **Uygula** düğmesine basın.
2. Bir anahtarı açın. Kaynak belgeyi, izin verilen aralığı ve değer yoksa ne olacağını okuyun.
3. **Etkin değeri bul** bölümünde kapsamı ve varsa seçiciyi girin. Geçmişteki durumu görmek için **Geçmiş bir ana göre** kutusunu işaretleyin; geçerlilik anı ile bilinme anı ayrı girilir.
4. Değişiklik için **Değer öner** düğmesine basın. Kapsamı, seçiciyi, yeni değeri, geçerlilik tarihlerini ve gerekçeyi girin.
5. **Kontrol et** düğmesine basıp etkin değer ile yeni değeri karşılaştırın. Ardından **Karara gönder** düğmesini kullanın.
6. İkinci kişi **Öneriler ve kararlar** sekmesinde kaydı açar, gerekçesini yazar ve **Onayla** veya **Reddet** düğmesine basar.
7. **Takvim** sekmesinde başlangıcı ileride olan onaylı değerleri görün.
8. Eski bir değere dönmek için kaydın **Tarihçe** bölümünde **Bu değeri yeniden öner** düğmesine basın. Bu yeni bir öneridir ve yeniden karar ister.
9. **Sistem tanımları** sekmesi tanımları sahibi olan belgeye göre sayar. **Kullanım sağlığı** sekmesi hangi tanımın sahip denetiminin kayıtlı olduğunu gösterir.

10. **Şirket kuralları** sekmesi, kaynakların şirkete bıraktığı kurallar içindir: etki yöntemi, varış kontrol listesi, sefer kapatma, yönetim gözden geçirmesinin üç kuralı, yük kural seti, römorkör işini kapatma kuralı, emniyet kültürü ile müşteri değeri yöntemleri yardımcının kullanım kuralı ve gizli bildirim metinleri. **Yeni sürüm gir** bölümünü açın, dayanağı yazın ve soruları doldurun.
11. Başka bir kişi gerekçe yazıp **Şirket kuralı olarak onayla** düğmesine basar. Bu kurala bağlı adımlar o zaman açılır. Kayıtlar, yapıldıkları sürümü saklar.
12. **Liman listesi** ve **Tedarikçi listesi** aynı sekmede girilir: **Kayıt ekle** düğmesine basıp kod ve ad yazın (en çok 500). Kayıtlar bir girişi ancak onaydan sonra seçebilir. Yalnız ad değişiyorsa kodu koruyun. **Talim aralıkları** kuralı her acil durum için bir gün sayısı tutar. Onaylı kural yoksa acil durum ekranı sonraki talim tarihini göstermez.
13. Siber işler için önem ölçeğini, müdahale yöntemini, geri yükleme ve kapatma kuralını ve kurtarma hedefleriyle birlikte zorunlu kontrol listesini girin. Personel değişimi için devir teslim kuralını girin; kabul edilebilecek açık noktalar arasında **Seyahat ve vize** yoksa hiçbir plan onaylanamaz, çünkü üründe seyahat veya vize kaynağı yoktur. Bir kaynağı yalnız, onaylayan kişi onun bilinmeyen kalmasını kabul edebilecekse işaretleyin. Sertifika ve kanıtların karşılanma oranı için iki zorunlu kayıt listesini girin.

## Durumlar ne anlama gelir
- **Uygulandı:** tanım üründe kayıtlıdır. Etkin bir değeri olduğu anlamına gelmez.
- **Sahibinin sayfasında yönetilir:** değer başka bir sayfada düzenlenir; bağlantıyı kullanın.
- **Henüz uygulanmadı:** kaynak belge tanımlar ama hiçbir ürün işlevi okumaz. Değeri yoktur.
- **Yapılandırılmadı:** bu kapsam için onaylı değer yoktur. Sıfır veya hazır anlamına gelmez.
- **Belirsiz / Engellendi / Bilinmiyor:** değer güvenle belirlenemedi; nedeni altında yazar.
- **Karar bekliyor / Onaylandı / Reddedildi:** önerinin durumu. Onaylanan değer etkinleştirilmiş sayılmaz; sayfa bunu ayrıca yazar.
- **Zamanlandı / Süresi doldu / Tarihsel:** başlangıcı ileride olan, bitişi geçmiş ve artık seçili olmayan değerler.

## Yapamazsınız / dikkat
- Yeni tanım ekleyemez, tanımın aralığını veya kapsamını değiştiremezsiniz.
- Kendi önerinizi onaylayamaz veya reddedemezsiniz. Aynı kapsam için aynı anda tek öneri bekleyebilir.
- Kayıtlar silinmez ve değiştirilmez. Geçmiş değer bugün için izin vermez.
- Onay, kimseye gemi veya römorkör operasyonu yetkisi vermez.
- Etki analizi, çoklu onay, takvim iptali, etkinleştirme ve kullanım bildirimi henüz yoktur. Sayfa bunları bilinmiyor veya yapılandırılmadı olarak gösterir.
- Kurgusal örnek öneriler onaylanamaz. Kurgusal örnek şirket kuralları deneme için onaylanabilir; gerçek kullanımdan önce değiştirin.
- Üzerinde çalıştığınız bir şirket kuralı sürümünü onaylayamazsınız. Onaylı sürüm değiştirilemez; yeni sürüm girin. Aynı kuralın önceki ve geri çekilen sürümleri de buna dahildir.
- Şirket kuralı, uzman onayı veya mevzuata uygunluk kanıtı değildir.

## Sorun olursa
- **Aynı kapsam için bekleyen bir öneri zaten var:** kaydı açın ve önce ona karar verilmesini isteyin.
- **Kayıt bu arada değişti:** **Güncel durumu yükle** düğmesine basıp değişikliğinizi yeniden yapın.
- **İzin verilen aralığın dışında:** tanımın aralığına bakın; aralık bu sayfadan değişmez.
- **Sonuç bilinmiyor:** **Yeniden dene** düğmesi aynı isteği gönderir, ikinci bir öneri oluşturmaz.
- **Bu değeri siz önerdiniz:** karar yetkisi olan başka bir kişiden isteyin.
- **Parametreleri görme yetkiniz yok:** yetkiyi **Kullanıcılar ve yetkiler** sayfasını yöneten kişiden isteyin.

## İlgili sayfalar
