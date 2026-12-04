---
key: cyber-incident
title: Siber olaylar
roles: [DPA, Master, Support / Engineering]
permissions: [cyber.incident.read, hse.safety_event.read]
related: [safety-events, cyber-control, cyber-readiness, dpa-dashboard, notification-escalation]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfada bir geminin **siber vakaları** tutulur; türü **Siber** olan açık emniyet olayları ve aksiyonları da listelenir. Vaka siber çalışmayı koordine eder; olanların ana kaydı emniyet olayıdır.

## Kim kullanır
- **Master:** vaka açmak ve sınırlandırma önermek için.
- **DPA:** başkalarının yazdığı bir vakayı değerlendirmek ve açık olayları izlemek için.
- **Support / Engineering:** hâlâ açık olan aksiyonları görmek için.

## Başlamadan önce
- Vakalar için `cyber.incident.read`, yazmak için `cyber.incident.write`, değerlendirmek için `cyber.incident.decide` yetkisi gerekir.
- Emniyet olayları için `hse.safety_event.read` gerekir. Gizli bildirimler bu sayfada hiçbir zaman görünmez ve sayılmaz.
- Vaka açmak veya değiştirmek için bir gemi seçin.

## Adım adım
1. Gerçek bir acil durumda önce geminin prosedürlerine göre hareket edin. Vakayı sonra yazın.
2. Sayfayı açın ve bir gemi seçin. **Siber vakalar** bölümünde **Yeni vaka** formunu açın.
3. Özeti ve ilk gördüğünüz şeyi yazın. Saat kesin değilse nedenini yazın. Varsa emniyet olayını bağlayıp **Kaydet** düğmesine basın.
4. Vakanın hiçbir sürümünü yazmamış bir kişi kaydı açar ve **Vakayı değerlendir** formuyla emniyete ve kişisel verilere etkisini kaydeder.
5. Bir şeyin yalıtılması gerekiyorsa **Sınırlandırma öner** formunu kullanın. Başka bir kişi öneriyi geri gönderir veya reddeder.
6. Metni değiştirmek için **Düzeltme başlat** formunu kullanın ve gerekçe yazın. Vaka bundan sonra yeniden değerlendirilmelidir.

## Durumlar ne anlama gelir
- **Bildirildi:** vaka yazıldı, değerlendirilmedi.
- **Değerlendirildi:** bir kişi etkileri kaydetti. Yayımlanmış önem ölçeği olmadığı için önem **Değerlendirilmedi** olarak kalır.
- **Sınırlandırma koordine ediliyor:** bir öneri var. Hiçbir sisteme bir şey gönderilmedi.
- **Gecikmiş:** aksiyonun termini geçmiştir.

## Yapamazsınız / dikkat
- Burada vaka kapatılamaz ve sınırlandırma onaylanamaz. Sayfa, eksik olan kaynakları listeler.
- Bir vakanın herhangi bir sürümünü yazdıysanız onu değerlendiremezsiniz. Yaptığınız öneri hakkında karar veremezsiniz.
- Parola, anahtar, ağ adresi veya saldırı ayrıntısı yazmayın. Sunucu bunları reddeder.
- Vaka hiçbir zaman bir emniyet olayını kapatmaz ve bir bekletmeyi kaldırmaz.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bu emniyet olayının zaten bir siber vakası var:** mevcut vakayı açın.
- **Beklediğiniz kayıt listede yok:** olay ve aksiyon listeleri en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
