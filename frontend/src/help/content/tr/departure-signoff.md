---
key: departure-signoff
title: Kalkış hazırlığı ve Kaptan kararı
roles: [Master, Shore Operations, Technical Superintendent]
permissions: [departure.readiness.read, departure.decide]
related: [today, fleet, defects, safety-events, certificate-command-center, data-trust-center]
screenshots: [1, 2, 3, 4, 5, 6, 7, 9]
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, seçilen gemi ve planlanan kalkış aralığı için **tavsiye niteliğinde bir hazırlık değerlendirmesi** gösterir ve atanmış Kaptanın kararını kaydeder. Cevapladığı soru şudur: "Mürettebat, teknik, yasal, acil durum ve emniyet olayları kaynakları bu aralık için ne söylüyor ve neden?" Kalkışı serbest bırakma, bekletme veya reddetme kararı **Kaptanındır** (13.03 §2). Sistem kalkışa izin vermez; kaydedilen onay bir kalkış izni (clearance) değildir.

## Kim kullanır
- **Master:** değerlendirmeyi ve "Neden" listesini inceleyip Serbest bırak, Beklet veya Reddet kararını gerekçesiyle kaydetmek için (13.03 §2).
- **Shore Operations / Technical Superintendent:** değerlendirmeyi ve kayıtlı Kaptan kararlarını salt okunur izlemek için. Kıyı ekibi Kaptanın yerine karar kaydedemez.

## Başlamadan önce
- Üst bağlam çubuğunda **doğru şirketin** seçili olduğunu doğrulayın. Sayfa yalnız kapsamınızdaki gemileri listeler (13.03 §1).
- Sayfayı görmek için kalkış hazırlığı okuma yetkisi gerekir.
- Karar kaydetmek için karar yetkisi tek başına yetmez: bu gemi için **güncel bir Kaptan atamanız** olmalıdır. Atama yoksa sayfa "Bu gemi için güncel Kaptan atamanız yok. Kararlar salt okunurdur." der.

## Adım adım
1. Sayfa, görebildiğiniz tüm gemilerin **Kaptan kararları** listesiyle açılır. Bir satır kararı okunur hâlde açar; karar düzenlenmez ve silinmez. Yeni bir hazırlık değerlendirmesi için **Yeni** düğmesine basın ve sorulursa gemiyi seçin.
2. **Planlanan kalkış aralığı** bölümünde "Kalkış tarihi" ve "Sefer bitiş tarihi" alanlarını doldurup **Hazırlığı değerlendir** düğmesine basın.
3. **Değerlendirme** satırında durum rozetini, "Güncel" veya "Öngörü" kipini, "Değerlendirme zamanı" ve "Geçerlilik sonu" bilgisini okuyun.
4. Değerlendirme bölümündeki kategori listesinde Mürettebat, Teknik, Yasal, Acil durum ve Emniyet olayları sonuçlarına bakın.
5. **Neden** listesini okuyun. Her satır geçmeyen bir gözlemi, nedenini sözcüklerle ve kaynağını gösterir. **Kaynağı aç**, durumu çözen kayda veya şirket ayarına götürür. Beklenmeyen bir satırı kaynağın kendi sayfasında inceleyin.
6. Değerlendirme güncel ve Hazır değilse **Serbest bırakma neden kullanılamıyor** bölümünü okuyun. Bölüm, aralık öngörüyse bunu belirtir, henüz geçmeyen kategorileri sonuçlarıyla listeler ve Yasal (gerekli sertifikaların onaylı listesi yok) ve Emniyet olayları (onaylı şiddet politikası yok) için hangi şirket ayarının eksik olduğunu açıklar. Bu yalnız sunucunun kategorilerini açıklar; kapıyı değiştirmez.
7. **Kaptan kararları** bölümünde daha önce kaydedilmiş kararları ve geçerliliklerini görün.
8. Kaptan iseniz **Kaptan kararını kaydet** bölümünde Serbest bırak, Beklet veya Reddet seçin, "Atama" listesinden atamanızı seçin, "Gerekçe" yazın (10–2000 karakter) ve **Kaydet** düğmesine basın.
9. **Kalkış için emniyet bilgileri** bölümünde operasyonu ve yerini, sorumlu kişiyi, gerekliliği, risk değerlendirmesini, izin numarasını, toolbox konuşmasını ve hava durumunu ekleyin. Kişiler ve kayıtlar adıyla seçilir. Taslak eksik olabilir. İncelemeye gönderin. `departure.context.verify` yetkisi olan başka bir kişi gerekçe yazarak onaylar veya iade eder. Tehlikeler ve kontroller, okuma yetkiniz varsa bağlı risk değerlendirmesinden gelir. Değerlendirmeyi tazelemek için **Yenile** düğmesini kullanın.

## Durumlar ne anlama gelir
- **Hazır:** kayıtlı kaynaklarda geçmeyen gözlem yok. Bu yalnız bilgidir; kalkış kararı yine Kaptanındır.
- **Koşullu:** en az bir kaynak koşul bildiriyor. Bu değerlendirmede Serbest bırak seçeneği açılmaz.
- **Hazır değil:** en az bir kaynak "Kaldı" sonucu veriyor. Diğer kategorilerin geçmesi bunu dengelemez.
- **İnceleme gerekli:** en az bir girdi "Bilinmiyor". Yetkili bir kişinin bakması gerekir.
- **Geçti / Koşul / Kaldı / Bilinmiyor:** kategori listesindeki kategori sonucu. **Bilinmiyor**, kaynağın okunamadığını veya veri olmadığını gösterir; "Geçti" ya da "Hazır" anlamına gelmez. Acil durum kategorisi şu durumda geçer: her acil durumun onaylı rol cetveli ve onaylı talim aralığı vardır, görevli her kişi tüm sefer boyunca gemidedir, incelenmiş son talim tüm sefer boyunca günceldir ve geçen ekipmanı yazar ya da son günden önce bir talim planlanmıştır, açık veya bağımsız inceleme olmadan tek kişinin kaldırdığı kritik talim bulgusu yoktur ve mürettebatın en çok %25'i geçen ay bu gemideki talimleri kaçırmıştır (SOLAS III/19). Eksik cetvel, aralık veya kayıt Bilinmiyor; kritik görevdeki kişinin gemide olmaması, gecikmiş veya hiç yapılmamış talim Kaldı; planlanmış talim olmadan sefer sırasında zamanı dolan talim veya sefer sırasında ayrılan görevli kişi koşuldur. Yasal kategorisi, şirketin gerekli sertifika listesini ikinci bir kişi onaylayana kadar Bilinmiyor kalır. Yasal kategorisi veri güven sinyallerini de (DATA_TRUST_*) içerir; veri güven okuma yetkisi yoksa Yasal Bilinmiyor görünür. Emniyet olayları yalnız emniyet olayı kaynağı tam kapsamlıysa ve açık yüksek şiddetli olay bildirmiyorsa Geçti gösterir. Hangi açık olayların kalkışı engellediğini tanımlayan onaylı bir şiddet politikası yoksa, açık yüksek şiddetli olay kayıtlı olmasa bile Emniyet olayları SAFETY_EVENT_SEVERITY_POLICY_UNCONFIGURED ile Bilinmiyor görünür; açık olayları Olaylar ve ramak kala sayfasında inceleyin.
- **Öngörü:** aralık bugünü kapsamıyor. Bu yalnızca planlama öngörüsüdür ve serbest bırakılamaz.
- **Güncel / Bayat — girdiler değişti:** kayıtlı bir kararın geçerliliği. Girdiler değişince önceki karar bayat olur ve silinmez.

## Yapamazsınız / dikkat
- Emniyet bilgileri hazırlık sonucunu, değerlendirmeyi veya kararı hiçbir zaman değiştirmez. İzin numarası yalnız metindir ve denetlenmez.
- Sistem kalkışa izin vermez ve hiçbir durumu kalkış izni olarak göstermez. Kaydedilen karar, atanmış Kaptanın kendi insan kaydıdır.
- Serbest bırakma yalnızca güncel bir "Hazır" değerlendirmede kaydedilebilir; her kategori geçmelidir. Bir kategori geçmediği sürece Serbest bırak sunulmaz; nedeni **Serbest bırakma neden kullanılamıyor** bölümünde yazar. Hazır olsa bile serbest bırakma kararı Kaptanındır; sistem onay vermez. "Beklet ve Reddet her zaman bir gerekçeyle kaydedilebilir."
- Her karar için gerekçe zorunludur. Kayıtlı kararlar değiştirilmez; yeni karar yeni bir kayıt olur.
- Değerlendirme bayatsa veya çevrimdışıysanız karar kaydedilemez; önce yenileyin.

## Sorun olursa
- **Çevrimdışısınız:** değerlendirme güncel olmayabilir ve onay devre dışıdır. Bağlantı gelince yenileyin (13.03 §10).
- **Bu geminin kalkış hazırlığına erişiminiz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Beklenmeyen hazırlık durumu:** "Neden" listesini açın; kaynak yanlış görünüyorsa kontrol sahibine ya da alan uzmanına iletin.
- **Bir pozisyon için sağlık belgesi gereksinimi tanımlı değil:** mürettebat sonucu bilinmiyor kalır. O pozisyonun sağlık belgesi gereksinimini girip onaylatın, sonra yenileyin.
- **Sonuç belirsiz:** "Tekrar dene" aynı komutu gönderir. Yeni bir karar yazmayın.
- **Karar geçmişi değişti / Değerlendirme değişti:** "Yeniden yükle" ile güncel değerlendirmeyi inceleyip öyle karar verin.
- **Komut kabul edilmedi:** ekran görüntüsü, zaman ve adımlarla destek ekibine bildirin.
- **Bir değişiklik ikinci bir kişiyi bekliyor:** bir kişi hazırlık kontrollerinin aradığını azalttı. Başka bir kişi onaylayana kadar önceki durum sayılır.
- **Kim onaylar:** değişikliği yazmamış ve o kayıt için yetkisi olan herkes. Aynı kişinin ikinci hesabı sayılmaz.
- **Hesabınız bir kişiye bağlı değil:** bir değişikliği onaylamak, bir sertifikayı, bir personel sertifikasını veya bir iş emrini doğrulamak ve bir yetkinliği onaylamak için İK'nın bir kişiye bağladığı bir hesap gerekir. Hesapları kişilere İK, kişinin sayfasında bağlar; o zamana kadar ekran bunu söyler ve form göstermez. Kimse yazdığı bir sertifikayı veya kendi personel sertifikasını, hiçbir hesabıyla doğrulamaz.
- **Az kişili mürettebat:** onaylayan kişinin gemide olması gerekmez. Karadaki teknik, personel veya emniyet sorumlusu aynı ekrandan onaylar. Kaydı kimin yazdığı bilinmiyorsa yetkisi olan herkes onaylayabilir.

## İlgili sayfalar
