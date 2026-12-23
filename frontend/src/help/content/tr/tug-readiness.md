---
key: tug-readiness
title: Römorkör hazırlık kapısı
roles: [Tug Master, Master, Tug Operations Coordinator, Shore Operations]
permissions: [mode.tug, tug.read, tug.write]
related: [tug-assignment, tug-crew-readiness, tug-equipment-readiness, towage-risk-briefing, towage-execution]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Hazırlık kapısı, bir römorkör atamasının operasyona hazırlığını kaynak kontrollerinden **tavsiye niteliğinde** değerlendirir ve atanmış Tug Master'ın veya Kaptan'ın **GO/NO-GO kararını** gerekçesiyle kaydetmesini sağlar. Cevapladığı soru şudur: "Mürettebat, ekipman, PMS, sertifika, iletişim, hava, çekiş gücü payı, atama ve brifing kontrolleri ne diyor ve hangi engeller var?" Değerlendirme bir karar değildir: "Sistem asla GO vermez; GO/NO-GO kararını gerekçesiyle yalnızca atanmış Kaptan veya Römorkör Kaptanı kaydeder."

## Kim kullanır
- **Tug Master / Kaptan:** değerlendirmeyi ve engelleri inceleyip GO veya NO-GO kararını kaydetmek için (13.03 §3).
- **Römorkör operasyon koordinatörü / Kıyı operasyonları:** hazırlık durumunu ve engelleri izlemek için; karar vermezler (13.03 §7).

## Başlamadan önce
- Sayfa, görebildiğiniz tüm römorkörlerin gönderilmiş işlerini listeler; römorkör seçiliyken aynı liste yalnız onun işlerini gösterir. İş açıldığında o işin atamaları gelir ve atamadan bu sayfaya geçilir.
- Sayfayı bir atamadan açın: **Atama ve çakışmalar** sayfasında öneri altındaki **Operasyon hazırlık kapısı** bağlantısını kullanın. Atama seçili değilse sayfa "İşin atama listesinden bir atama seçin." gösterir.
- Karar kaydetmek için römorkör yazma yetkisi ve o römorkör için sunucuda kayıtlı bir **Görevlendirme** (Römorkör Kaptanı veya Kaptan) gerekir; atama da hâlâ Önerildi durumunda olmalıdır.
- Brifing tamamlanmadan READY olmaz: **Römorkaj risk ve brifing** yayımlanmış ve tüm katılımcılar tarafından teyit edilmiş olmalıdır (13.03 §3).

## Adım adım
1. **Değerlendirme** satırında durum rozetini okuyun. Yanındaki not "Tavsiye niteliğinde, GO kararı değildir." der.
2. **Gerekli çeki kuvveti (t)**, **Doğrulanmış mevcut çeki kuvveti (t)** ve **Çeki kuvveti payı (t)** değerlerini kontrol edin. Değer yoksa "Bilinmiyor" görünür.
3. **Kritik engeller**, **İnceleme gerekçeleri** ve **Koşullar** listelerindeki kodları inceleyin.
4. Kategori tablosunda her kategorinin (Mürettebat, Çekme yetkinliği, Ekipman, Çekme ekipmanı, PMS ve arızalar, Sertifikalar, İletişim, Hava durumu, Çeki kuvveti payı, Atama, Römorkaj risk ve brifing) sonucunu görün. Ayrıntı için **Kaynak kontrolleri** tablosundaki gerekçe kodlarını okuyun. Hava durumu satırındaki **Hava durumu kayıtları** bağlantısı bu iş için yazılan hava durumunu açar.
5. Karar yetkiniz varsa **Kaptan kararını kaydet** formunda **NO-GO** veya **GO** seçin, **Görevlendirme** ve **Gerekçe** girip **Kaydet** düğmesine basın.
6. Kayıtlı kararları **Kaptan kararları** listesinde görün.

## Durumlar ne anlama gelir
- **Hazır (READY):** tüm kaynak kontrolleri geçiyor (engel, bilinmeyen veya koşul yok). Bu bilgilendirmedir, karar değildir; GO kararını yine Tug Master veya Kaptan kaydeder.
- **Koşullu (CONDITIONAL):** "Koşullar" listesindeki koşullar geçerlidir. GO seçeneği kapalıdır ve sayfa şunu açıklar: "Bu değerlendirme KOŞULLU. GO için HAZIR değerlendirme gerekir: hangi koşulların GO'ya izin verdiğini tanımlayan bir kaynak yok, bu nedenle sunucu reddeder. Koşulları giderip yeniden değerlendirin veya NO-GO kaydedin."
- **Hazır değil (NOT_READY):** en az bir kritik engel var.
- **İnceleme gerekli (REVIEW_REQUIRED):** bazı kaynaklar bilinmiyor veya inceleme bekliyor. Bilinmeyen kontrol asla "Hazır" sayılmaz.
- **Geçti / Başarısız / Bilinmiyor:** tek bir kategori veya kontrolün sonucu.
- **GO / NO-GO:** Tug Master veya Kaptan tarafından kaydedilen insan kararı ve gerekçesi.

## Yapamazsınız / dikkat
- GO yalnızca READY (Hazır) bir değerlendirmeye karşı kaydedilebilir; sunucu CONDITIONAL, NOT_READY veya REVIEW_REQUIRED durumunda GO'yu reddeder. Sayfa GO seçeneğini yalnız HAZIR değerlendirmede açar; diğer durumlarda "GO yalnızca HAZIR bir değerlendirmeye karşı kaydedilebilir." der. NO-GO her durumda gerekçesiyle kaydedilebilir.
- Risk ve brifing tamamlanmadan veya katılımcı teyitleri eksikken READY oluşmaz; bu durumda GO seçeneği kapalıdır (13.03 §3).
- Kıyı kullanıcısının atama önerisi Tug Master'ın gemideki emniyet kararını ortadan kaldırmaz (13.03 §7).
- Değerlendirme kararınızdan önce değişirse karar kabul edilmez; güncel değerlendirmeyi yeniden inceleyin.
- Çevrimdışıyken komutlar devre dışıdır.

## Sorun olursa
- **"Değerlendirme değişti" mesajı:** **Yeniden yükle** ile güncel değerlendirmeyi inceleyip kararı yeniden verin.
- **"Sonuç belirsiz" mesajı:** **Yeniden dene** aynı komutu gönderir.
- **Hazırlık beklenmedik:** kategori tablosu ve kaynak kontrollerindeki gerekçeleri açın; kontrol sahibi veya alan uzmanıyla inceleyin (13.03 §10).
- **Yetki yok:** rol, römorkör ve görevlendirme bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bir değişiklik ikinci bir kişiyi bekliyor:** bir kişi hazırlık kontrollerinin aradığını azalttı. Başka bir kişi onaylayana kadar önceki durum sayılır.
- **Kim onaylar:** değişikliği yazmamış ve o kayıt için yetkisi olan herkes. Aynı kişinin ikinci hesabı sayılmaz.
- **Az kişili mürettebat:** onaylayan kişinin gemide olması gerekmez. Karadaki teknik, personel veya emniyet sorumlusu aynı ekrandan onaylar. Kaydı kimin yazdığı bilinmiyorsa yetkisi olan herkes onaylayabilir.

## İlgili sayfalar
