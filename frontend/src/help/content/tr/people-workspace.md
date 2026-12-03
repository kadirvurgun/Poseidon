---
key: people-workspace
title: Personel ve organizasyon
roles: [İK, İK Onaylayan, Kiracı Yöneticisi]
permissions: [hr.person.read, hr.employment.read, hr.legal_entity.read, hr.organization.read]
related: [crew-assignments, companies, user-admin]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfada temel İK kayıtları tutulur: kişiler, istihdam, şirketler, departmanlar ve her gemide beyan edilen pozisyonlar. Şu soruyu yanıtlar: "Kim, hangi şirkette, ne zamandan beri, hangi birimde çalışıyor?" Her kişinin tek kaydı vardır. Geminin mürettebat listesindeki gemi adamı ile bu sayfadaki kişi aynı kayıttır.

## Kim kullanır
- **İK:** kişi, istihdam ve departman taslağı ekler, şirket bilgilerini düzeltir.
- **Kaydı hazırlayandan başka bir onaylayan:** kişiyi doğrular, istihdamı ve departmanı onaylar.
- Yetkisi olan diğer kullanıcılar yalnız okur.

## Başlamadan önce
- İK bilgileri şirketin tamamına aittir. Bu yüzden İK yetkilerine ek olarak kiracı genelinde erişim gerekir.
- Gördükleriniz yetkinize bağlıdır. Okuyamadığınız bölümde "Yetkinizle görünmez." yazar.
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

## Durumlar ne anlama gelir
- **Taslak:** hazırlandı, ama doğrulanmadı veya onaylanmadı.
- **Doğrulandı:** kişi kaydını ikinci bir kişi kontrol etti. Kişi türü değişirse kayıt yeniden Taslak olur.
- **Etkin / Sona erdi / İptal edildi:** onaylı istihdam sürüyor, bitti ya da taslakken geri çekildi.
- **Kullanımdan kalktı:** departman veya numara artık kullanılmıyor. Geçmişi ve kodu kalır.
- **Kayıtlı değil:** bu bilgiyi henüz kimse girmedi. Olumsuz bir yanıt değildir.
- **Ad gizli / Ad kayıtlı değil / Ad okunamıyor:** adı görme yetkiniz yok, ad girilmemiş ya da korumalı depolama adı açamıyor.

## Yapamazsınız / dikkat
- Kendi hazırladığınız kaydı onaylayamaz ve doğrulayamazsınız.
- Onaylı departman burada düzenlenmez ve taşınmaz. Bunun için onaylı bir organizasyon değişikliği gerekir; bu özellik henüz yok.
- Departman erişim yetkisi vermez. Yetki, Kullanıcılar ve yetkiler sayfasında verilir.
- Gerekçe ve kaynak alanlarına sağlık, kimlik belgesi veya başka kişisel bilgi yazmayın.
- Kayıtlar silinmez. Hatalı kayıt iptal edilir, sonlandırılır veya kullanımdan kaldırılır ve geçmişte kalır.
- Sözleşme, ücret, izin ve vardiya bu sayfada tutulmaz.

## Sorun olursa
- **Kişi kaydı doğrulanmamış:** istihdam, kişi doğrulandıktan sonra onaylanabilir.
- **Şirketin sürenin tamamını kapsayan işveren rolü yok:** önce şirkete işveren rolünü ekleyin.
- **Bu departman kodu daha önce kullanılmış:** başka bir kod seçin; kodlar yeniden kullanılmaz.
- **Başlangıç tarihi gelecekte:** departmanı o tarihte veya sonrasında onaylayın.
- **Kayıt bu arada değişti:** **Yenile**'ye basın ve değişikliği yeniden yapın.
- **Sonuç bilinmiyor:** **Yeniden dene**'ye basın. Aynı istek iki kez kaydedilmez.

## İlgili sayfalar
