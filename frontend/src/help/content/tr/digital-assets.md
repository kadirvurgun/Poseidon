---
key: digital-assets
title: Dijital altyapı envanteri
roles: [Technical Superintendent, Master, Shore Operations]
permissions: [cyber.asset.read, cyber.asset.write]
related: [cyber-control, cyber-incident, cyber-readiness]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Görebildiğiniz her geminin dijital altyapısını tek listede tutarsınız: ağ cihazları, sunucular, iş istasyonları, OT kontrolcüleri, navigasyon, haberleşme ve uydu terminalleri. Her kayıt için cihaz sınıfı, üretici, model, yazılım/firmware sürümü, tip onayı veya sertifika referansı, bağlantı durumu ve son kontrol tarihi beyan edilir. Kayıtlar siber kontrollerin ve siber olayların andığı sistem envanteriyle aynıdır; ayrı bir liste değildir.

## Kim kullanır
- **Teknik müdür / gemi zabitleri:** kayıt ekler, günceller, pasife alır.
- **Siber güvenlik sorumlusu:** inceleme gerektiren kayıtları izler ve kontrollerde kullanır.
- **Diğer yetkili kullanıcılar:** listeyi ve kayıt geçmişini görüntüler.

## Başlamadan önce
- Listeyi görmek için siber varlık okuma, kayıt eklemek ve değiştirmek için siber varlık yazma ve geminin düzenleme yetkisi gerekir.
- Bağlı ekipman seçimi yalnız ekipman sicilini okuma yetkiniz varsa sunulur ve isteğe bağlıdır.
- Son kontrolün en fazla kaç gün eski olabileceği ve yazılım sürümünde 2.1.0.4 gibi dört parçalı sürümlere izin verilip verilmeyeceği şirket kuralıdır (**Siber envanter kuralı**, Parametreler ve sistem tanımları › Şirket kuralları sekmesi). Kuralı bir kişi girer, başka bir kişi onaylar. Liste sayfası onaylı kuralı ve eşiği gösterir; kural yoksa "eşik tanımlı değil" yazar ve hiçbir gün sayısı varsayılmaz.

## Adım adım
1. Liste görebildiğiniz tüm gemilerin kayıtlarını gemi sütunuyla gösterir; gemi, cihaz sınıfı, bağlantı durumu, kritiklik, inceleme ve durum filtrelerini kullanın.
2. **Yeni** ile önce gemiyi seçin, sonra kod ve ad girin. Diğer alanlar isteğe bağlıdır.
3. Bilmediğiniz alanı boş bırakın: "Bilinmiyor" olarak kalır ve sizin yerinize doldurulmaz.
4. Yazılım sürümünü cihazda göründüğü gibi yazın; ağ adresine benzeyen değer reddedilir. Şirket kuralı izin veriyorsa yalnız bu alanda 2.1.0.4 gibi dört parçalı sürüm kabul edilir: değer yalnız tek bir sürümden oluşmalı (ör. "2.1.0.4", "v2.1.0.4 build 7"); port ("10.0.0.1:8080"), ikinci adres, "/24" gibi ön ek, IPv6, MAC ve parola reddedilir.
5. Bir satırı açıp **Düzenle** ile bilgileri değiştirin; son kontrol tarihi bugünden ileri olamaz.
6. Artık kullanılmayan kaydı **Pasife al** ile en az 10 karakterlik gerekçe girerek pasife alın; gerekirse kayıt sayfasında **Geri al** ile geri açın.

## Durumlar ne anlama gelir
- **İnceleme gerekli:** cihaz sınıfı, BT/OT, kritiklik, üretici, model, yazılım sürümü, tip onayı, bağlantı durumu veya son kontrol tarihinden en az biri beyan edilmemiş.
- **İnceleme gerekli — son kontrol şirket sınırından eski:** onaylı kural bir yaş sınırı koymuş ve son kontrol günü bu sınırdan eski. Sınır yoksa bu sebep hiç görünmez.
- **Beyan tamamlandı:** bu alanların hepsini bir kişi doldurmuş. Sistemin güvenli, onaylı veya hazır olduğu anlamına gelmez.
- **Bilinmiyor:** alan beyan edilmemiş; "hayır" veya "uygun değil" sayılmaz.
- **Envanterde / Pasif:** kayıt kullanımda ya da pasife alınmış; pasif kayıt geçmişte ve onu anan vakalarda kalır.

## Yapamazsınız / dikkat
- POSEIDON ağları veya cihazları taramaz; liste yalnız kişilerin beyanıdır.
- Parola, anahtar, ağ adresi, port veya istismar ayrıntısı girilemez; böyle bir metin reddedilir.
- Pasif bir gemiye yeni kayıt eklenemez; mevcut kayıtlar düzeltilebilir.
- Tip onayı alanı yalnız referanstır; sertifikanın kendisi doküman yönetiminde kalır.
- Her değişiklik kayıt geçmişine ve işlem geçmişine yazılır; değerler işlem geçmişinde gösterilmez.

## Sorun olursa
- **Bu kod gemide zaten kullanılıyor:** farklı bir kod seçin.
- **Kaydı başka biri değiştirdi:** sayfayı yenileyip yeniden deneyin.
- **Gemi pasif; yeni kayıt almaz:** kaydı aktif bir gemide oluşturun veya gemi yeniden aktifleştirilsin.
- **Çevrimdışısınız:** bağlantı gelince yeniden deneyin; bu sayfada kuyruğa alınan bir şey yoktur.

## İlgili sayfalar
