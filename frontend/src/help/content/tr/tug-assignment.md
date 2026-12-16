---
key: tug-assignment
title: Römorkör atama
roles: [Tug Operations Coordinator, Shore Operations, Tug Master]
permissions: [mode.tug, tug.read, tug.write, tug.plan.write]
related: [tug-job-board, tug-readiness, tug-crew-readiness, tug-equipment-readiness, towage-plan]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, gönderilmiş bir römorkör işi için **römorkör atama önerilerini** ve bunların diğer işlerle **çakışmalarını** gösterir. Cevapladığı soru şudur: "Bu işe hangi römorkör, hangi rol ve zaman aralığıyla önerildi, başka işlerle çakışıyor mu ve Tug Master öneriyi kabul etti mi?" Kıyı öneri yapar, Tug Master teyit eder; sayfa sevk veya serbest bırakma kararı vermez. Üstteki uyarı bunu yazar: "Sistem asla GO vermez."

## Kim kullanır
- **Römorkör operasyon koordinatörü / Kıyı operasyonları:** iş panosunda çakışma ve hazırlığı gördükten sonra atama önerisi yapmak için (13.03 §7).
- **Tug Master:** kendi römorkörüne yapılan öneriyi bağlamıyla birlikte doğrulayıp kabul veya reddetmek için (13.03 §3).

## Başlamadan önce
- Sayfa, görebildiğiniz tüm römorkörlerin gönderilmiş işlerini listeler; römorkör seçiliyken aynı liste yalnız onun işlerini gösterir. İşi açtığınızda o işin atamaları gelir.
- Öneri yapmak için römorkör yazma ve plan yazma yetkisi gerekir; iş **Gönderildi** durumunda olmalıdır.
- Öneriye yanıt vermek için o römorkör için sunucuda kayıtlı bir **Görevlendirme** (Römorkör Kaptanı veya Kaptan) gerekir. Öneriyi yapan kişi kendi önerisine yanıt veremez.

## Adım adım
1. Listeden bir işi, satırına veya **Görüntüle** düğmesine basarak açın. İş detayındaki **Atamalar ve hazırlık** bağlantısı da bu sayfayı açar.
2. Mevcut önerilerde **Durum**, **Römorkör Kaptanı onayı**, **Rol**, **Planlanan başlangıç** ve **Planlanan bitiş** bilgilerini okuyun.
3. **Çakışmalar** bölümünde diğer işlerle zaman ve kaynak çakışmalarını, sonuç rozetini ve gerekçe kodunu görün.
4. Yeni öneri için **Atama öner** formunda **Römorkör**, **Planlanan başlangıç**, **Planlanan bitiş** ve **Rol** (Lider, Destek, Eskort) seçin. **Atamanın sorumlusu** için römorkör işine sahip olabilen bir rol seçin. İsterseniz **Bu atamanın gerekçesi**, uzaklık ve varışa kalan dakikayı (ETA) ekleyin; yazılan uzaklık veya süre için kaynağı da yazılır. Sonra **Atama öner** düğmesine basın.
5. Tug Master olarak **Görevlendirme** seçin, gerekirse **Gerekçe** yazın ve **Kabul et** ya da **Reddet** düğmesine basın. Reddetmek için gerekçe zorunludur.
6. Öneriyi kaldırmak için gerekçe yazıp **Öneriyi geri çek** düğmesini kullanın.
7. Her önerinin altındaki **Operasyon hazırlık kapısı** ve **Mürettebat ve çekme yetkinliği** bağlantılarıyla hazırlık ekranlarına geçin.

## Durumlar ne anlama gelir
- **Önerildi / Geri çekildi:** önerinin yaşam döngüsü. Önerildi, römorkörün sevk edildiği anlamına gelmez.
- **Bekliyor / Kabul edildi / Reddedildi:** Tug Master'ın öneriye verdiği yanıt. Kabul, öneri kapsamının teyididir; GO kararı değildir.
- **Geçti / Başarısız / Bilinmiyor:** çakışma kontrolünün sonucu. Bilinmiyor, kontrol için yeterli kaynak olmadığını gösterir; "çakışma yok" anlamı taşımaz.
- **Çakışma gözlenmedi; girdiler hâlâ eksik olabilir.:** gözlenen çakışma yok, ancak bu tam bir uygunluk sonucu değildir.
- **Talep bu öneriden sonra değişti; yeni bir öneri gerekli.:** iş talebi önerinin dayandığı revizyondan sonra değişti.

## Yapamazsınız / dikkat
- Yazılım uzaklık veya varış zamanı hesaplamaz. Boş değer, bunu kimsenin bildirmediği anlamına gelir. **Bildirilme zamanı** değerlerin ne zaman verildiğini gösterir.
- Kıyıdan yapılan atama önerisi Tug Master'ın gemideki emniyet kararını ortadan kaldırmaz (13.03 §3, §7).
- Öneriyi yapan kişi aynı öneriyi kabul edemez; yanıt yalnız o römorkör için görevlendirilmiş kişiye aittir.
- Taslak veya iptal edilmiş iş için öneri yapılamaz.
- Çevrimdışıyken komutlar devre dışıdır.

## Sorun olursa
- **"Sonuç belirsiz" mesajı:** **Yeniden dene** aynı komutu gönderir; yeni bir öneri oluşturmayın.
- **"Kayıt değişti" mesajı:** **Yeniden yükle** ile güncel kaydı inceleyin, sonra yeniden işlem yapın.
- **"Bu işlem için yetkiniz yok." / "Bu kayda erişiminiz yok.":** rol, römorkör ve görevlendirme bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklenmeyen çakışma:** gerekçe kodunu not edip ilgili işin sorumlusuyla inceleyin.

## İlgili sayfalar
