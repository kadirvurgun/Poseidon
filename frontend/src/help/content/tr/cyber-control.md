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
Bu sayfada tek bir geminin iki kaydı tutulur: **IT ve OT sistemleri** listesi ile kanıtları ve bağımsız incelemesiyle **siber kontroller**.

## Kim kullanır
- **Master ve Technical Superintendent:** sistemleri listelemek ve kontrolleri yazmak için.
- **DPA:** başkalarının yazdığı bir kontrolü incelemek için.
- **Support / Engineering:** kayıtlı bilgileri okumak için.

## Başlamadan önce
- Okumak için `cyber.asset.read` ve `cyber.control.read` yetkileri gerekir. Yazmak için `cyber.asset.write` veya `cyber.control.write` gerekir ve gemi düzenleme kapsamınızda olmalıdır.
- İncelemek için `cyber.control.approve` yetkisi gerekir.
- Ekipman ve kanıt, yalnız kendi ekranlarında okuyabiliyorsanız bağlanabilir.

## Adım adım
1. Sayfayı açın ve bir gemi seçin.
2. **IT ve OT sistemleri** bölümünde **Yeni sistem** formunu açın. Kod ve ad yazın, türü ve kritikliği seçin, varsa ekipmanı bağlayın. **Kaydet** düğmesine basın.
3. **Siber kontroller** bölümünde **Yeni kontrol** formunu açın. Tehdidi, olası sonucu ve gözleminizi yazın. İlgili sistemleri ve kanıtları işaretleyin.
4. Gönderim öncesi eksik görünen alanları tamamlayın, sonra kontrolü incelemeye gönderin.
5. Kontrolün hiçbir sürümünü yazmamış bir kişi kaydı açar, gerekçe yazar ve onaylar, geri gönderir veya reddeder.
6. Bilgiler sonradan değişirse yeni bir taslak açın. Onaylanan sürüm geçmişte kalır.

## Durumlar ne anlama gelir
- **Taslak / geri gönderildi:** kontrol düzenlenebilir.
- **İncelemede:** bir kişi karar verene kadar metin kilitlidir.
- **Onaylandı:** bir kişi kaydın içeriğini doğruladı. Geminin güvenli olduğunu göstermez.
- **Bilinmiyor:** değer girilmemiş. Bilinmeyen hiçbir zaman iyi sayılmaz.

## Yapamazsınız / dikkat
- Parola, anahtar, ağ adresi veya saldırı ayrıntısı yazmayın. Sunucu bunları reddeder.
- Bir kontrolün herhangi bir sürümünü yazdıysanız veya düzenlediyseniz onu hiçbir zaman inceleyemezsiniz; son düzenleyen başkası olsa bile.
- **Uygulandı** ve **Saptanmadı** için bağlı kanıt gerekir.
- Üründe onaylı gerekli kontrol listesi, kurtarma hedefi ve geri yükleme testi olmadığı için hiçbir kontrol geminin gerekliliği olarak yayımlanamaz.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bağlı kanıtın daha yeni bir sürümü var:** kontrolü geri gönderin ve kanıtı yeniden bağlayın.
- **Kayıt bu arada değişti:** **Yenile** düğmesine basıp adımı tekrarlayın.

## İlgili sayfalar
