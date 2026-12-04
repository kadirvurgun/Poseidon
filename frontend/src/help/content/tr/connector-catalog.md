---
key: connector-catalog
title: Bağlantı tanımları
roles: [Tenant Admin, Support / Engineering]
permissions: [integration.connector.read, integration.connector.write, integration.connector.approve, integration.run.read, integration.run.start, integration.run.review, integration.run.activate]
related: [integration-mapping, integration-events, integration-hub]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Başka bir sistemin nasıl bağlandığını yazmak, onaylı bağlantıyı bir gemi için kullanıma almak ve her çalışmayı incelemek için bu sayfayı kullanın.

Gelen satırlar hiçbir zaman doğrudan kayıtlara girmez. Önce bir kişi inceler, sonra bir içe aktarmayı tamamlar.

## Kim kullanır
- **Support / Engineering:** tanımı yazar (`integration.connector.write`) ve çalışma başlatır (`integration.run.start`).
- **Tenant Admin:** tanımı onaylar (`integration.connector.approve`), kullanıma alır (`integration.run.activate`) ve çalışmaları inceler (`integration.run.review`).
- Çalışmaları kullanan herkesin ayrıca `integration.run.read` iznine ihtiyacı vardır.

## Başlamadan önce
- Erişiminiz şirketin bütün gemilerini kapsamalıdır.
- Gelen veri bağlantısı için başka bir kişi bir alan eşlemesini onaylamalıdır.
- Arayüz bağlantısı için izin verilen adres listesini ve gizli bilgi deposu kaydını kurulumu işleten kişi ayarlar. Kontrollü dosya bağlantısı bunlara ihtiyaç duymaz.

## Adım adım
1. **Yeni bağlantı tanımı** düğmesine, sonra **Taslağı düzenle** düğmesine basın. **Engelleyen maddeler** listesindeki eksikleri tamamlayın ve **İncelemeye gönder** düğmesine basın.
2. Başka bir kişi gerekçe yazar ve **Metni onayla** düğmesine basar.
3. **Kullanıma al** bölümünde gemiyi ve onaylı alan eşlemesini, giden veri için veri alanını seçin. Gerekçe yazın ve **Kullanıma al** düğmesine basın.
4. **Gemilerde kullanım** bölümünde bir dosya seçip **Dosyayı oku** düğmesine basın veya **Çalışma başlat** düğmesine basın. İlk çalışmada **Yalnız denetle, kaydetme** seçeneğini açık bırakın.
5. Çalışmayı açın. Kullanılamayan satırları okuyun ve diğer sistemde düzeltin.
6. Çalışmayı **Yalnız denetle, kaydetme** seçeneği olmadan yeniden başlatın.
7. Başka bir kişi **Çalışmalar** listesini açar, içeriği denetler, gerekçe yazar ve **Kabul et** veya **Reddet** düğmesine basar.
8. Gelen içerik için **İçe aktarmaya devam et** düğmesine basın ve içe aktarmayı aynı tarayıcı oturumunda tamamlayın. Giden dosya için **Dosyayı indir** düğmesine basın.

## Durumlar ne anlama gelir
- **Kullanıma alınmaya hazır:** metin onaylıdır ve eksik yoktur. Henüz veri taşınmaz.
- **Alındı, inceleme bekliyor** ve **Hazırlandı, inceleme bekliyor:** bir kişi karar vermelidir.
- **Kabul edildi, içe aktarma açıldı:** kayıtlar yalnız içe aktarma tamamlanınca değişir.
- **Sonraki denemeyi bekliyor:** sunucu 1, 5 ve 15 dakika sonra yeniden dener.
- **Başarısız, otomatik deneme kalmadı:** nedeni düzeltin, sonra **Yinele** düğmesine basın.
- **Gönderildi, sonuç bilinmiyor:** önce diğer sisteme sorun. Sunucu, bir kişi istemeden yeniden göndermez.
- **Sağlık durumu** yalnız gerçek çalışmalardan gelir. **Bilinmiyor**, henüz biten bir çalışma olmadığını gösterir.

## Yapamazsınız / dikkat
- Tanımı veya eşlemeyi yazan kişi onu onaylayamaz ve kullanıma alamaz. Çalışmayı başlatan kişi onu inceleyemez. Önceki bir çalışmayı tekrarlayan çalışma için de böyledir. Zamanlanmış çalışmayı, tanımı yazmamış ve kullanıma almamış bir kişi kabul eder.
- Hiçbir alana parola, anahtar veya belirteç yazmayın. Bunlara benzeyen metin reddedilir ve kaydedilmez.
- Yeni sürüm, kullanımdaki bağlantıyı değiştirmez. Kullanımı sonlandırın ve yeni sürümü kullanıma alın.
- Giden veri gemi ve ekipmanla sınırlıdır. Başka bir sistemden mesaj alma kullanılamaz.
- **FICTIONAL** işaretli dosyalar yalnız test içindir.

## Sorun olursa
- **Çalışma için eksik olan var:** bu sayfadaki liste her eksiği adıyla gösterir. Adres listesini ve gizli bilgi deposu kaydını kurulumu işleten kişi ayarlar.
- **Başka bir çalışma hâlâ açık:** onu açın, sonra inceleyin veya sonlandırın.
- **Güncel hedefe uyan onaylı alan eşlemesi yok:** eşlemeyi açın, yeniden kaydedin ve onaylatın.
- **Bu kayıt başka yerde değişti:** **Yeniden yükle** düğmesine basın, sonra değişikliğinizi yeniden girin.

## İlgili sayfalar
