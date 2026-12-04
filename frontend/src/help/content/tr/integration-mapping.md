---
key: integration-mapping
title: Alan eşlemeleri
roles: [Tenant Admin, Support / Engineering]
permissions: [integration.connector.read, integration.mapping.read, integration.mapping.write, integration.mapping.approve]
related: [connector-catalog, integration-events, integration-hub]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Başka bir sistemin hangi alanının hangi POSEIDON alanını dolduracağını yazmak ve bunu başka bir kişiye onaylatmak için kullanılır.

**Bu sayfa veri taşımaz.** Eşlemeyi, elle girdiğiniz örnek değerlerle denetleyebilirsiniz. Çalışmalar onaylı sürümü kullanır ve **Bağlantı tanımları** sayfasından başlatılır.

## Kim kullanır
- **Support / Engineering:** eşlemeyi yazar ve denetler (`integration.mapping.write`).
- **Tenant Admin:** eşlemeyi okur ve karar verir (`integration.mapping.approve`).

## Başlamadan önce
- Bağlantı tanımı bulunmalıdır. Tanım veri almalı ve eşlemenin veri alanını kapsamalıdır.
- Yetkiniz şirketin bütün gemilerini kapsamalıdır.
- Diğer sistemin alan listesini hazır bulundurun.

## Adım adım
1. **Yeni alan eşlemesi** düğmesine basın. Bağlantıyı, kısa kodu ve hedefi seçip **Taslağı kaydet** düğmesine basın.
2. **Taslağı düzenle** düğmesine basın. Her kaynak alanı yoluyla, örneğin `/vessel/name`, ve türüyle ekleyin.
3. Kaydı tanıtan kaynak alanı işaretleyin. Önce **Değer değişmez**, sonra **Kaydı tanıtır** kutusunu seçin.
4. **Hedef alan ekle** listesinden bir alan seçin. Kaynak alanını, dönüştürme adımlarını ve değer okunamazsa ne olacağını belirleyin.
5. **Taslağı kaydet** düğmesine basın ve **Engelleyen maddeler** listesini tamamlayın.
6. **Örnek değerlerle denetle** bölümünde uydurma değerler girip **Denetle** düğmesine basın.
7. **İncelemeye gönder** düğmesine basın. Başka bir kişi eşlemeyi gerekçe yazarak onaylar, iade eder veya reddeder.

## Durumlar ne anlama gelir
- **Bütün örnek değerler atanabildi:** eşleme bu değerleri dönüştürebiliyor. Gerçek verinin doğru olduğunu kanıtlamaz.
- **Satırı reddet, Satırı inceleme için beklet, Çalışmayı durdur:** eşlemenin böyle bir satır için öngördüğü işlemdir.
- **Boş gönderildi** ve **Yok:** iki ayrı durumdur. Eksik alan için yazılan değer yalnız alan hiç yoksa kullanılır.
- **Metin onaylandı:** ikinci bir kişi eşlemeyi uygun buldu. Bağlantı bu eşlemeyle kullanıma alındığında çalışmalar bu sürümü kullanır.

## Yapamazsınız / dikkat
- Yalnız uydurma örnek değerler kullanın. Gerçek ad, belge numarası veya parola girmeyin.
- Örnek denetimi mevcut kayıtlara bağlantıları denetlemez. Bunu içe aktarma sırasında hedef modül yapar.
- Doğrulama durumu gibi yalnız POSEIDON'un belirlediği alanlar hedef olamaz.
- Formül veya program yazılamaz. Yalnız listedeki dönüştürme adımları vardır.
- Herhangi bir sürümü yazan kişi karar veremez. Onaylı eşleme değişmez; yeni sürüm başlatın. Kullanımdaki bağlantı, kullanımı sona erene kadar kendi sürümünü korur.

## Sorun olursa
- **Hedefin alanları son kayıttan sonra değişti:** taslağı açın, atamaları denetleyin ve yeniden kaydedin.
- **Değerin türü uymuyor:** **Tarih olarak oku** gibi bir dönüştürme adımı ekleyin veya kaynak alanın türünü düzeltin.
- **Bu kayıt başka yerde değişti:** **Yeniden yükle** düğmesine basın, sonra değişikliğinizi tekrar girin.

## İlgili sayfalar
