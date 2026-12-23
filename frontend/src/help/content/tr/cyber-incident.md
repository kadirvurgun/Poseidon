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
Sayfa, görebildiğiniz bütün gemilerin **siber vakalarıyla** açılır; bir gemi seçtiğinizde yalnız onun vakaları görünür; türü **Siber** olan açık emniyet olayları ve aksiyonları da listelenir. Vaka siber çalışmayı koordine eder; olanların ana kaydı emniyet olayıdır.

## Kim kullanır
- **Master:** vaka açmak, sınırlandırma önermek ve OT sistemindeki bir önleme yetki vermek için.
- **DPA:** başkalarının yazdığı bir vakayı değerlendirmek, sınırlandırmaya yetki vermek, geri yüklemeyi ve kapatmayı kabul etmek için.
- **Support / Engineering:** hâlâ açık olan aksiyonları görmek için.

## Başlamadan önce
- Vakalar için `cyber.incident.read`, yazmak için `cyber.incident.write`, karar vermek için `cyber.incident.decide`, gemide yetki vermek için `cyber.ot.authorize` yetkisi gerekir.
- Adımlar üç şirket kuralı kullanır: önem ölçeği, müdahale yöntemi, geri yükleme ve kapatma kuralı. Sayfa eksik kuralı adıyla gösterir ve girildiği yere götürür. Kural, kimin onaylayabileceğini de belirtir.
- Emniyet olayları için `hse.safety_event.read` gerekir. Gizli bildirimler bu sayfada hiçbir zaman görünmez ve sayılmaz.
- Vaka açmak veya değiştirmek için bir gemi seçin.
- Yetkiler tek tek verilir, paket hâlinde verilmez. Özellikle `cyber.ot.authorize` gemideki her kişiye ayrı verilir. Vakayı yazan veya değiştiren ya da bir önlemi uygulayan kişi, bu vakanın önlemlerini yetkilendiremez, geri gönderemez, reddedemez, doğrulayamaz veya çürütemez. Bu yüzden bir gemi sistemi vakası üç yetkili kişi ister: yazan, karar veren ve gemideki sorumlu. Yalnız BT vakası iki kişi ister.
- Kurgusal örnekte kapatma kuralının izleme süresi 60 dakikadır. Kendi kuralınız kendi süresini belirler.

## Adım adım
1. Gerçek bir acil durumda önce geminin prosedürlerine göre hareket edin. Vakayı sonra yazın.
2. Sayfayı açın ve listenin üstündeki **Yeni** düğmesine basın; hangi gemi için olduğunu seçin. Gemi zaten seçiliyse düğmenin adı **Yeni vaka** olur.
3. Özeti ve ilk gördüğünüz şeyi yazın. Saat kesin değilse nedenini yazın. Varsa emniyet olayını bağlayıp **Kaydet** düğmesine basın.
4. Vakada hiçbir şey hazırlamamış bir kişi **Vakayı değerlendir** formuyla önemi, emniyete etkiyi ve kişisel verilere etkiyi kaydeder.
5. Bir şeyin yalıtılması gerekiyorsa **Sınırlandırma öner** formunu kullanın. OT sisteminde önce gemideki sorumlu kişi yöntemin sorularını yanıtlar. Sonra başka bir kişi sınırlandırmaya yetki verir, öneriyi geri gönderir veya reddeder.
6. Yetki verilen önlemi sayfadaki süre içinde elle uygulayın. Ardından zamanı ve ne görüldüğünü kaydedin. Etkiyi başka bir kişi doğrular.
7. Yalıtılacak bir şey yoksa, hiçbir şey hazırlamamış bir kişi sınırlandırma gerekmediğini kaydeder. Bunun için bağlı kanıt gerekir.
8. **Geri yüklemeyi kaydet** formunda etki ve geri yükleme sorularını yanıtlayın. Başka bir kişi kabul eder. Kuraldaki izleme süresi o zaman başlar.
9. İzleme süresi dolunca **Kapatma iste** formunu kullanın. İzleme, kişisel veriler ve kayıtlarla ilgili soruları yanıtlayın, kişisel verilerin etkilenip etkilenmediğini belirtin. Vakayı başka bir kişi kapatır.
10. Sonradan yeni bilgi çıkarsa vakayı yeniden açın ve nedeni seçin.
11. Açık bir vakanın metnini değiştirmek için **Düzeltme başlat** formunu kullanın ve gerekçe yazın. Vaka bundan sonra yeniden değerlendirilmelidir; eski sınırlandırmalar artık sayılmaz.

## Durumlar ne anlama gelir
- **Bildirildi:** vaka yazıldı, değerlendirilmedi.
- **Değerlendirildi:** bir kişi önemi ve etkileri kaydetti. Onaylı ölçek yoksa önem **Değerlendirilmedi** olarak kalır.
- **Sınırlandırma koordine ediliyor:** bir öneri var ya da bir kişi sınırlandırma gerekmediğine karar verdi. POSEIDON hiçbir sisteme bir şey göndermez.
- **Geri yükleme incelemede / İzleme / Kapatma incelemede:** sıradaki kişinin kayıtlı yanıtları denetlemesi gerekir veya izleme süresi sürüyor.
- **Kapatıldı:** başka bir kişi kapatmayı kabul etti. Kural sürümleri ve yanıtlar geçmişte kalır.
- **Gecikmiş:** aksiyonun termini geçmiştir.

## Yapamazsınız / dikkat
- Şu an yapılamayan adım, form yerine nedenini gösterir. Bilinmeyen hiçbir zaman etkisiz sayılmaz.
- Bir şirket kuralı değişirse henüz kabul edilmemiş iş yeni sürümle yeniden yapılır. Hiçbir şey sessizce aktarılmaz.
- Süresi dolan yetki kullanılamaz. İptal edip yeni bir öneri yapın.
- Bir vakada herhangi bir şey hazırladıysanız o vakada karar veremezsiniz. Yaptığınız öneriye yetki veremez ve etkisini doğrulayamazsınız.
- Parola, anahtar, ağ adresi veya saldırı ayrıntısı yazmayın. Sunucu bunları reddeder.
- Vaka hiçbir zaman bir emniyet olayını kapatmaz ve bir bekletmeyi kaldırmaz.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Önem ölçeği değişti:** vakayı yeniden değerlendirin.
- **Bu emniyet olayının zaten bir siber vakası var:** mevcut vakayı açın.
- **Beklediğiniz kayıt listede yok:** olay ve aksiyon listeleri en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.
- **Bir önlem etkisiz kaldı:** aynı sistemde işe yarayan sonraki bir önlemi kaydedin veya önleme gerek olmadığına yeniden karar verin.
- **Geri yükleme yetkilendirilmiş bir önlem istiyor:** açıkça BT olmayan bir sistem veya sistemsiz bir vaka, ancak gemide yetkilendirilen, uygulanan ve doğrulanan bir **Elle geri yükle** önleminden sonra geri yüklenir. Yetki süresi dolduysa önlemi iptal edip yeniden önerin.
- **Kanıt eksik, değişmiş veya size açık değil:** geri yükleme adımında güncel kanıtı seçin; kanıtı açamayan karar verici, açabilen bir kişiden ister.
- **Kişisel verilerin etkilendiği doğrulandı:** bu değişmez; yalnızca yeni bir değerlendirme değiştirir.

## İlgili sayfalar
