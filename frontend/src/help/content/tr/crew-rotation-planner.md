---
key: crew-rotation-planner
title: Mürettebat rotasyon planı
roles: [Shore Operations]
permissions: [crew.read, crew.rotation.read, crew.rotation.write, crew.rotation.review, crew.rotation.apply]
related: [crew-assignments, crew-eligibility]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Kimin ne zaman katılacağını, kimi değiştireceğini veya hangi gemiye nakledileceğini önceden planlamanızı sağlar. Plan bir öneridir. Yalnız onaylanmış bir plan taslak görevlendirme oluşturabilir; kimseyi gemiye katılmış saymaz.

## Kim kullanır
- **Mürettebat planlama:** planı hazırlar ve gönderir.
- **Planın hiçbir sürümünü hazırlamayan başka bir yetkili:** planı onaylar, geri gönderir veya reddeder.
- **Plan uygulama yetkisi olan kişi:** onaylı plandan görevlendirmeyi oluşturur.

## Başlamadan önce
- Rotasyon planlarını okuma yetkisi ve gemiye erişim gerekir. Hazırlama, inceleme ve uygulama (`crew.rotation.apply`) ayrı yetkilerdir. Uygulamak için mürettebat görevlendirmesi yazma yetkisi de gerekir.
- Onay için şirketin **devir teslim kuralı** gerekir. Eksikse sayfa adını yazar.
- Kişinin, görebildiğiniz bir gemide mürettebat kaydı olmalıdır.
- Yetkiler tek tek verilir. `crew.rotation.apply` ayrıca verilir; onaylayan kişinin uygunluk kontrolünü görmesi için `crew.eligibility.read` yetkisi de gerekir.
- Bir plan en çok 366 günü kapsar; daha uzun bir dönem kontrol edilemez ve reddedilir.

## Adım adım
1. Kişinin katılacağı gemiyi seçin.
2. **Mevcut mürettebat** bölümünde atama ve sözleşme bitişlerine bakın.
3. **Rotasyon planı ekle**'yi açın. Kişiyi ve plan nedenini seçin.
4. Pozisyonu, değişim tarihini ve önerilen süreyi girin. Değişimde, ayrılacak çalışma arkadaşının atamasını da seçin. **Taslağı kaydet**'e basın.
5. Eksik alan kalmayınca **Onaya gönder**'e basın.
6. Başka bir yetkili **Karar ve geçmiş** bölümünü açar ve kaynakları okur: bu gemideki pozisyona uygunluk ve seyahat bilgisi. POSEIDON'da seyahat bilgisi yoktur; bu yüzden her zaman bilinmiyor görünür.
7. Bu kişi devir teslim kuralının sorularını yanıtlar, kural izin veriyorsa her bilinmeyen kaynağı adıyla kabul eder, gerekçe yazar ve onaylar. Uygun değilse planı geri gönderir veya reddeder.
8. Onay geçerliyken **Görevlendirmeyi oluştur** düğmesini kullanın. Personel modülünde bir taslak görevlendirme oluşur.

## Durumlar ne anlama gelir
- **Taslak:** hazırlanıyor.
- **Gönderildi:** başka bir yetkilinin incelemesini bekliyor.
- **Geri gönderildi:** gerekçeye göre düzeltilip yeniden gönderilebilir.
- **Onaylandı:** gösterilen zamana kadar uygulanabilir.
- **Görevlendirme oluşturuldu:** plan tamamlandı. Personel modülünde devam edin.
- **Reddedildi / İptal edildi:** plan kapandı, geçmişi saklanır.

## Yapamazsınız / dikkat
- Herhangi bir sürümü yazan veya gönderen kişi, plan geri gönderilmiş olsa bile onu onaylayamaz.
- Kişinin aynı dönemde başka bir görevlendirmesi olamaz. Mevcut görevlendirmeyi önce personel modülünde bitirin.
- Onaydan sonra kural, personel kayıtları veya dönem değişirse plan artık uygulanamaz. Yeni bir taslak açın veya planı iptal edin.
- Plan emniyetli donatımı, diğer atamaları veya seyahati değiştirmez. Bunlar için Atama ve giriş/çıkış sayfasını kullanın.
- Kendi hazırladığınız planı inceleyemezsiniz.
- Notlara sağlık, pasaport veya aile bilgisi yazmayın.

## Sorun olursa
- **Zorunlu alanlar eksik:** planın altındaki listeyi tamamlayın.
- **Seçilen kişi veya pozisyon kullanılamıyor:** kayıt artık bu gemide görünmüyor. Sayfayı yenileyip yeniden seçin.
- **Bu adım mevcut durumda yapılamaz:** plan bu arada başka bir duruma geçmiş. **Yenile**'ye basın.
- **Dönem 366 günden uzun:** yeni bir taslakta kısaltın.
- **Uygularken bir kişi veya pozisyon kullanılamıyor:** göremediğiniz başka bir gemideki mürettebat çakışıyor olabilir veya kayıt kaldırılmıştır. İlgili tüm gemileri gören bir kişiye başvurun.

## İlgili sayfalar
