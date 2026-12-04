---
key: people-workspace
title: Personel ve organizasyon
roles: [Shore Operations, Tenant Admin]
permissions: [hr.person.read, hr.employment.read, hr.legal_entity.read, hr.organization.read, hr.leave.read, hr.absence.read, hr.leave.calendar.read]
related: [crew-assignments, companies, user-admin]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfada temel İK kayıtları tutulur: kişiler, istihdam, şirketler, departmanlar ve her gemide beyan edilen pozisyonlar. **İzin** bölümünde izin talepleri, izin bakiyesi ve gerçek devamsızlık da tutulur. Sayfa şu soruyu yanıtlar: "Kim, hangi şirkette, ne zamandan beri, hangi birimde çalışıyor?" Her kişinin tek kaydı vardır. Geminin mürettebat listesindeki gemi adamı ile bu sayfadaki kişi aynı kayıttır.

## Kim kullanır
- **İK:** kişi, istihdam ve departman taslağı ekler, şirket bilgilerini düzeltir.
- **Kaydı hazırlayandan başka bir onaylayan:** kişiyi doğrular, istihdamı ve departmanı onaylar.
- **İK ve yetkili ikinci bir kişi:** biri izin talebini, bakiye girişini veya devamsızlığı hazırlar, diğeri karar verir.
- Yetkisi olan diğer kullanıcılar yalnız okur.

## Başlamadan önce
- İK bilgileri şirketin tamamına aittir. Bu yüzden İK yetkilerine ek olarak kiracı genelinde erişim gerekir.
- Gördükleriniz yetkinize bağlıdır. Okuyamadığınız bölümde "Yetkinizle görünmez." yazar.
- İznin kendi yetkileri vardır. İstihdamı görmek izni görmek anlamına gelmez. Kimin olmadığını görmek de izin türünü veya nedenini göstermez.
- Adlar şifreli saklanır ve yalnız mürettebat kimlik yetkisiyle görünür. Yetkiniz yoksa "Ad gizli" görürsünüz.
- Değişiklik için sunucu bağlantısı gerekir.

## Adım adım
1. **Kişiler** bölümünde ad veya sicil numarasıyla arayın ya da **Kişi türü**, **Kayıt durumu** ve **Şirket** ile süzün. **Uygula**'ya basın. Arama metni adres çubuğunda tutulmaz.
2. Kişiyi açın. Kişi kartında tür, kayıt durumu, istihdam, atamalar, mürettebat kayıtları ve geçmiş görünür.
3. Listede olmayan birini eklemek için **Kişi ekle**'ye basın. Türü ve **Kaynak** alanını seçip **Taslağı kaydet**'e basın.
4. Yetkili başka bir kişi kaydı kontrol eder, gerekçe yazar ve **Kişi kaydını doğrula**'ya basar.
5. Kişi kartında **İstihdam ekle**'yi açın. Şirketi, sicil numarasını ve istihdam türünü girin. Saat dilimini ve başlangıcı yazıp **Taslağı kaydet**'e basın.
6. İstihdamı açın. Yetkili başka bir kişi gerekçe yazıp **Onayla**'ya basar. Sonradan bitirmek için **Kaydı sonlandır**'ı kullanın.
7. **Organizasyon** bölümünde şirketi açın. Bilgilerini, resmî kayıt numaralarını ve şirket rollerini tamamlayın. **Etkinleştirme için eksik** satırı kalan bilgileri gösterir.
8. **Departmanlar** altında **Departman ekle**'ye basın, kod ve ad girin, gerekiyorsa üst departmanı seçin. Taslağı yetkili başka bir kişi onaylar.
9. **Pozisyonlar** bölümünde her gemide beyan edilen pozisyonları görün. Bunlar mürettebat listesinde değiştirilir.
10. **İzin** bölümünü, sonra **İzin türleri**'ni açın. **İzin türü ekle**'ye basın; şirketi, kodu, adı ve bakiye tutulup tutulmayacağını seçin. Türü yetkili başka bir kişi onaylar.
11. **Şirket bakiyesi** tutulan türler için istihdamı açıp **İzin bakiyesi**'ne basın. **Bakiye gir**'i açın, **Açılış bakiyesi**'ni seçin; dakikayı, tarihi ve belge numarasını girin. Girişi yetkili başka bir kişi onaylar.
12. **İzin talepleri** içinde **Yeni izin talebi**'ne basın. Şirketi ve kişiyi, sonra izin türünü, başlangıcı ve bitişi seçin. Bakiye tutuluyorsa **Çalışma dakikası**'nı girin. **Taslağı kaydet**'e basın.
13. Taslağı açıp **Onaya gönder**'e basın. Yetkili başka bir kişi talebi açar ve **Onayla**'ya ya da neden seçerek **Reddet**'e basar.
14. Henüz başlamamış onaylı izni iptal etmek için **İptal iste**'ye basın. İptali yetkili başka bir kişi onaylar veya reddeder.
15. Biri gerçekten gelmediyse **Devamsızlıklar**'ı açıp **Devamsızlık kaydet**'e basın. Gerçek zamanları girin. Varsa onaylı izni bağlayın. Yetkili başka bir kişi **Devamsızlığı doğrula**'ya basar.
16. Bitiş boş bırakıldıysa kişi döndüğünde **Dönüşü kaydet**'e basın. Yetkili başka bir kişi **Dönüşü doğrula**'ya basar.
17. **Kim yok** bölümünde şirketi ve haftayı seçin. Her gün için onaylı izin **Plan**, kaydedilen devamsızlık **Gerçekleşen** olarak görünür.

## Durumlar ne anlama gelir
- **Taslak:** hazırlandı, ama doğrulanmadı veya onaylanmadı.
- **Doğrulandı:** kişi kaydını ikinci bir kişi kontrol etti. Kişi türü değişirse kayıt yeniden Taslak olur.
- **Etkin / Sona erdi / İptal edildi:** onaylı istihdam sürüyor, bitti ya da taslakken geri çekildi.
- **Kullanımdan kalktı:** departman veya numara artık kullanılmıyor. Geçmişi ve kodu kalır.
- **Onay bekliyor:** izin talebi veya bakiye girişi gönderildi, ikinci kişi henüz karar vermedi. Bekleyen talebin dakikaları bakiyeden ayrılmıştır.
- **İptal istendi:** ikinci kişi iptali onaylayana kadar izin geçerlidir.
- **Bakiye tanımlı değil:** onaylı açılış bakiyesi yok. Bu, sıfır da sınırsız da demek değildir.
- **Kaydedildi, doğrulanmadı / Dönüş doğrulanmadı:** devamsızlığı veya dönüşü bir kişi girdi, ikinci kişi henüz kontrol etmedi.
- **Kayıtlı değil:** bu bilgiyi henüz kimse girmedi. Olumsuz bir yanıt değildir.
- **Ad gizli / Ad kayıtlı değil / Ad okunamıyor:** adı görme yetkiniz yok, ad girilmemiş ya da korumalı depolama adı açamıyor.

## Yapamazsınız / dikkat
- Kendi hazırladığınız kaydı onaylayamaz ve doğrulayamazsınız. Bir kez düzenlediğiniz departman veya izin taslağını, sonradan başkası kaydetse de onaylayamazsınız.
- Yalnız bir kişiye ait hesap onaylayabilir, reddedebilir veya doğrulayabilir.
- Onaylı departman burada düzenlenmez ve taşınmaz. Bunun için onaylı bir organizasyon değişikliği gerekir; bu özellik henüz yok.
- Departman erişim yetkisi vermez. Yetki, Kullanıcılar ve yetkiler sayfasında verilir.
- Gerekçe ve kaynak alanlarına sağlık, kimlik belgesi veya başka kişisel bilgi yazmayın.
- Kayıtlar silinmez. Hatalı kayıt iptal edilir, sonlandırılır veya kullanımdan kaldırılır ve geçmişte kalır.
- POSEIDON yasal izin hakkını, iş günlerini veya resmî tatilleri hesaplamaz. Bakiyeyi ve çalışma dakikasını kişiler girer.
- Başlamış izin iptal edilemez. Gönderilmiş talep düzenlenmez: geri çekip yenisini hazırlayın.
- Onaylı izin planı devamsızlığı kanıtlamaz. Devamsızlık kaydı da planı veya bakiyeyi değiştirmez.
- İzin onayı gemi görevini, atamaları veya geminin hazırlık durumunu değiştirmez. Mürettebat planını ayrıca değiştirin.
- Hastalık, tanı veya sağlık belgesi bilgisi yazmayın. Kaynak alanına yalnız boşluksuz, kısa belge numarası girilir.
- Sözleşme, ücret ve vardiya bu sayfada tutulmaz.

## Sorun olursa
- **Kişi kaydı doğrulanmamış:** istihdam, kişi doğrulandıktan sonra onaylanabilir.
- **Şirketin sürenin tamamını kapsayan işveren rolü yok:** önce şirkete işveren rolünü ekleyin.
- **Bu departman kodu daha önce kullanılmış:** başka bir kod seçin; kodlar yeniden kullanılmaz.
- **Başlangıç tarihi gelecekte:** departmanı o tarihte veya sonrasında onaylayın.
- **Kişinin bu dönemde zaten izni var:** diğer talebi geri çekin veya iptal edin ya da başka tarih seçin.
- **Bu izin türü için onaylı açılış bakiyesi yok:** önce açılış bakiyesini girin ve onaylatın.
- **Bakiye bu talep için yeterli değil:** **İzin bakiyesi**'ne bakın; bekleyen ve onaylı talepler zaten düşülmüştür.
- **Kayıt bu arada değişti:** **Yenile**'ye basın ve değişikliği yeniden yapın.
- **Sonuç bilinmiyor:** **Yeniden dene**'ye basın. Aynı istek iki kez kaydedilmez.

## İlgili sayfalar
