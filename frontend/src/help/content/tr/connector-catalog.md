---
key: connector-catalog
title: Bağlantı tanımları
roles: [Tenant Admin, Support / Engineering]
permissions: [integration.connector.read, integration.connector.write, integration.connector.approve]
related: [integration-mapping, integration-events, integration-hub]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Başka bir sistemin nasıl bağlanabileceğini yazmak ve metni başka bir kişiye onaylatmak için kullanılır.

**Bu sayfa hiçbir şeyi bağlamaz.** Kurulumda bağdaştırıcı, gizli bilgi deposu ve çalışan görev yoktur. Bağlantı her zaman **Yapılandırılmadı**, sağlık durumu her zaman **Bilinmiyor** görünür; onaydan sonra da böyledir.

## Kim kullanır
- **Support / Engineering:** tanımı yazar (`integration.connector.write`).
- **Tenant Admin:** metni okur ve karar verir (`integration.connector.approve`).

## Başlamadan önce
- Yetkiniz şirketin bütün gemilerini kapsamalıdır.
- İzin verilen adres listesini kurulumu işleten kişi belirler. Liste yoksa arayüz bağlantısı için taslak kaydedebilirsiniz, ancak incelemeye gönderemezsiniz.
- Gizli bilgi deposundaki kaydın adı gerekir. Parola veya anahtar gerekmez ve buraya yazılmamalıdır.

## Adım adım
1. **Yeni bağlantı tanımı** düğmesine basın. Kısa kodu ve adı girin, **Taslağı kaydet** düğmesine basın.
2. **Taslağı düzenle** düğmesine basın. Türü, yönü, protokolü, oturum açma yöntemini, veri alanlarını, çalışmanın başlamasını, önemi ve sorumluyu girin.
3. **İzin verilen adres** alanından seçim yapın. Adres elle yazılamaz.
4. Gizli bilgi deposundaki kaydın adını ve sürümünü girin, örneğin `erp/feed-key` ve `1`.
5. **Taslağı kaydet** düğmesine basın ve **Engelleyen maddeler** listesini tamamlayın.
6. **İncelemeye gönder** düğmesine basın.
7. Başka bir kişi tanımı açar, gerekçe yazar ve **Metni onayla**, **İade et** veya **Reddet** düğmesine basar.

## Durumlar ne anlama gelir
- **Metin onaylandı:** ikinci bir kişi metni uygun buldu. Bağlantı açılmadı.
- **İade edildi:** metin düzeltilip yeniden gönderilmelidir.
- **Kullanımdan kaldırıldı:** tanım artık kullanılmaz. Okunabilir kalır.
- **Etkinleştirmeyi engelleyenler:** bu kurulumda eksik olan parçalardır. Bu liste hiçbir zaman boş olmaz.

## Yapamazsınız / dikkat
- Bağlantı etkinleştirilemez, denenemez, duraklatılamaz ve başlatılamaz.
- Hiçbir alana parola, anahtar veya belirteç yazmayın. Bunlara benzeyen metin reddedilir ve kaydedilmez.
- Tanımın herhangi bir sürümünü yazan kişi, sonraki sürümler dahil karar veremez.
- Onaylı metin değişmez. Değiştirmek için **Yeni sürüm başlat** düğmesine basın.
- Bir alan eşlemesi kullandığı sürece bağlantı tanımı kullanımdan kaldırılamaz.

## Sorun olursa
- **Adres, izin verilen adres listesinde değil:** kurulumu işleten kişi listeyi değiştirmiştir. Başka bir adres seçin veya o kişiye başvurun.
- **Adresi ve gizli bilgi deposundaki kaydın adını görme izniniz yok:** bunları yalnız tanım yazan veya onaylayan kişi görür.
- **Bu kayıt başka yerde değişti:** **Yeniden yükle** düğmesine basın, sonra değişikliğinizi tekrar girin.

## İlgili sayfalar
