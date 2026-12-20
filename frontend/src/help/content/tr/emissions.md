---
key: emissions
title: Enerji ve emisyon
roles: [Master, Chief Engineer, Shore Operations, Regulatory / Assurance]
permissions: [operations.record.read, operations.record.write, operations.record.verify]
related: [emission-factors, emission-applicability, environmental-ops]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Sayfa her geminin yakıt raporlarını saklar. Bir gemi seçildiğinde şirketin bu raporlardan hesapladığı yıl göstergelerini gösterir: CII (MARPOL Ek VI Kural 28), EEOI (MEPC.1/Circ.684), AB ETS emisyonları ve teslim edilecek izinler, FuelEU Maritime sera gazı yoğunluğu ve dengesi. Üçüncü görünüm kayıt defterlerinden çamur ve atık dengesini gösterir.

## Kim kullanır
- **Kaptan / Başmühendis:** bir seferin veya dönemin yakıt raporunu yazar ve gönderir.
- **Kıyı operasyonları:** gönderilen raporu kayıt defterleri ve yakıt teslim fişleriyle doğrular veya gerekçesiyle iade eder.
- **Mevzuat / güvence:** yıl göstergelerini ve bir göstergenin neden bilinmediğini okur.

## Başlamadan önce
- Göstergeler yalnızca **Emisyon faktörleri** altında ikinci bir kişinin onayladığı faktör setlerini kullanır. Onaylı set yoksa ona ihtiyaç duyan her gösterge bilinmiyor olarak gösterilir.
- Römorkör ve 5.000 GT altındaki gemi CII için derecelendirilmez. Sayfa derece yerine bunu gerekçesiyle söyler.

## Adım adım
1. **Yeni** seçin ve gemiyi seçin. Başlangıç ve bitişi (UTC), AB kapsamını, limanları, mesafeyi, yükü ve kullanılan yakıtı girin.
2. Bilinmeyen değer gerekçesiyle bilinmiyor olarak girilir. Asla sıfır sayılmaz.
3. Taslağı kaydedin. Kayıt, gönderimden önce neyin eksik olduğunu gösterir.
4. **Gönder.** Rapor başladığı yıl içinde biter ve süresi geminin gönderilmiş başka bir raporuyla çakışmaz.
5. Başka bir kişi raporu doğrular veya gerekçesiyle iade eder. Doğrulanmış rapor gerekçeyle yeniden açılabilir.
6. Bir yılın göstergeleri için listeden gemiyi seçip **Yıl göstergeleri**ni, bir dönemin dengesi için **Çamur ve atık**ı açın.

## Durumlar ne anlama gelir
- **Bilinmiyor:** bir değer, yılın bir bölümünün raporu veya onaylı bir faktör seti eksik. Gerekçeler göstergenin yanında listelenir.
- **Uygulanmaz:** düzenleme bu aracı kapsamaz; gerekçe gösterilir.
- **Geçici:** bazı raporlar gönderildi ama henüz doğrulanmadı.

## Yapamazsınız / dikkat
- Bu göstergeler şirketin kendi hesaplamasıdır. Doğrulanmış emisyon raporu, DCS veya MRV bildirimi ya da idarenin verdiği bir derece değildir.
- CII düzeltme faktörleri, FuelEU havuzlama ve biriktirme ile AB ETS istisnaları uygulanmaz.
- Raporu yazan kişi onu doğrulayamaz.

## Sorun olursa
- **Gönderilmiş başka bir rapor bu süreyi kapsıyor:** dönemi değiştirin veya o raporun iade edilip düzeltilmesini sağlayın.
- **Rapor tamamlanmadı:** "Eksik" listesini tamamlayın.
- **Kayıt bu arada değişti:** yenileyin ve adımı tekrarlayın.

## İlgili sayfalar
