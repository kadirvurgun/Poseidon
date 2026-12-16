---
key: cyber-control
title: Siber kontroller
roles: [DPA, Master, Technical Superintendent, Support / Engineering]
permissions: [cyber.asset.read, cyber.control.read]
related: [cyber-readiness, cyber-incident, evidence-quality, data-trust-center]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Sayfa, görebildiğiniz bütün gemilerin siber kontrol listesiyle açılır. Bir gemi seçtiğinizde o geminin üç kaydı görünür: **IT ve OT sistemleri** listesi, kanıtları ve bağımsız incelemesiyle **siber kontroller** ve **geri yükleme testleri**.

## Kim kullanır
- **Master ve Technical Superintendent:** sistemleri listelemek ve kontrolleri yazmak için.
- **DPA:** başkalarının yazdığı bir kontrolü incelemek için.
- **Support / Engineering:** kayıtlı bilgileri okumak için.

## Başlamadan önce
- Okumak için `cyber.asset.read` ve `cyber.control.read` yetkileri gerekir. Yazmak için `cyber.asset.write` veya `cyber.control.write` gerekir ve gemi düzenleme kapsamınızda olmalıdır.
- İncelemek için `cyber.control.approve` yetkisi gerekir.
- Ekipman ve kanıt, yalnız kendi ekranlarında okuyabiliyorsanız bağlanabilir.

## Adım adım
1. Sayfayı açın. Listede bir satırı açın veya liste araç çubuğundaki **Gemi** alanından bir gemi seçin. **Yeni** düğmesi önce kaydın hangi gemi için olduğunu sorar.
2. **IT ve OT sistemleri** bölümünde **Yeni sistem** düğmesine basın. Her listenin satır menüsünde o kayıt için açık olan adımlar bulunur. Kod ve ad yazın, türü ve kritikliği seçin, varsa ekipmanı bağlayın. **Kaydet** düğmesine basın.
3. **Siber kontroller** bölümünde **Yeni kontrol** formunu açın. Tehdidi, olası sonucu ve gözleminizi yazın. İlgili sistemleri ve kanıtları işaretleyin.
4. Gönderim öncesi eksik görünen alanları tamamlayın, sonra kontrolü incelemeye gönderin.
5. Kontrolün hiçbir sürümünü yazmamış bir kişi kaydı açar, gerekçe yazar ve onaylar, geri gönderir veya reddeder.
6. Bilgiler sonradan değişirse yeni bir taslak açın. Onaylanan sürüm geçmişte kalır.
7. Bir geri yükleme testinden sonra **Yeni geri yükleme testi** formunu açın. Sistemi seçin; zamanları, bütünlük kontrolünü ve kapsamı girin. Verilerin hangi ana kadar tam olduğu bilinmiyorsa o zamanı boş bırakıp nedenini yazın.
8. `cyber.control.approve` yetkisi olan başka bir kişi testi açar, denetler ve doğrular veya geri gönderir. Geri gönderilen test yeni bir test olarak yeniden kaydedilir.

## Durumlar ne anlama gelir
- **Taslak / geri gönderildi:** kontrol düzenlenebilir.
- **İncelemede:** bir kişi karar verene kadar metin kilitlidir.
- **Onaylandı:** bir kişi kaydın içeriğini doğruladı. Geminin güvenli olduğunu göstermez.
- **Hedeflere göre sonuç:** ancak başka bir kişi testi doğruladıysa, test tam ve doğruysa, çok eski değilse, kurtarma süresi ile veri kaybı şirket listesindeki hedeflerin içindeyse karşılanmış sayılır.
- **Bilinmiyor:** değer girilmemiş. Bilinmeyen hiçbir zaman iyi sayılmaz.

## Yapamazsınız / dikkat
- Parola, anahtar, ağ adresi veya saldırı ayrıntısı yazmayın. Sunucu bunları reddeder.
- Bir kontrolün herhangi bir sürümünü yazdıysanız veya düzenlediyseniz onu hiçbir zaman inceleyemezsiniz; son düzenleyen başkası olsa bile.
- **Uygulandı** ve **Saptanmadı** için bağlı kanıt gerekir.
- Zorunlu kontrol listesi, kurtarma hedefleri ve yaş sınırı bir şirket kuralıdır. Onaylı liste yoksa hiçbir test sonucu karşılanmış olamaz.
- Erişim gözden geçirmesi de bir kontroldür. Listede ona verilen kodu kullanın.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bağlı kanıtın daha yeni bir sürümü var:** kontrolü geri gönderin ve kanıtı yeniden bağlayın.
- **Kayıt bu arada değişti:** **Yenile** düğmesine basıp adımı tekrarlayın.

## İlgili sayfalar
