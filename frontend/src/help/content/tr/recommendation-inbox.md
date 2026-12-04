---
key: recommendation-inbox
title: Öneri takibi
roles: [Master, Chief Engineer, Technical Superintendent, DPA / HSEQ]
permissions: [recommendation.read, recommendation.write, service.report.read]
related: [service-engineer-report, safety-inbox, decision-center, poseidon-copilot]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bir geminin yazılı önerilerini izlemek için kullanılır: kim ilgileniyor, ne zamana kadar ve nasıl sonuçlandı.

Öneriler iki yerden gelir: doğrulanmış servis raporları ve kişilerin yazdığı öneriler. Yapay zekâdan gelen öneri yoktur.

## Kim kullanır
- **Master, Chief Engineer, Technical Superintendent, DPA / HSEQ:** önerileri okur, sorumlu ve tarih belirler (`recommendation.write`).
- **Sorumlu:** öneriyi inceler, erteler veya kapatır.

## Başlamadan önce
- Gemi seçmelisiniz.
- Servis raporlarındaki önerileri görmek için servis raporu okuma yetkisi gerekir.

## Adım adım
1. Gemiyi seçin.
2. **Doğrulanmış servis raporlarında takibi açılmamış öneriler** altında **Takibe al** düğmesine basın veya **Öneri kaydet** ile yeni bir öneri yazın.
3. Alanı ve önceliği seçip kaydedin.
4. Öneriyi açın. **Sorumlu, öncelik ve tarih** bölümünde sorumluyu ve termini belirleyip gerekçe yazın.
5. Sorumlu **İncelemeye başla** düğmesine basar.
6. Sorumlu öneriyi sonucu ve gerekçesiyle kapatır veya yeni bir tarihle erteler.

## Durumlar ne anlama gelir
- **Açık:** kimse incelemeye başlamadı.
- **İncelemede:** sorumlu öneriyle ilgileniyor.
- **Ertelendi:** yazılan tarihte yeniden bakılacak.
- **Kapandı:** sonuç not edildi, uygulanmayacak veya başka yerde kayıtlı. Kapanmak işin yapıldığını kanıtlamaz.
- **İptal edildi:** takip gerekçesiyle bırakıldı.
- **Gecikmiş:** termin günü geçti ve öneri hâlâ açık.

## Yapamazsınız / dikkat
- Önerinin metni değiştirilemez. Metin kaynağına aittir.
- Öneriyi veya servis raporunu yazan ya da gönderen kişi sorumlu olamaz.
- Bu sayfa iş emri, arıza veya onay oluşturmaz. İş gerekiyorsa ilgili sayfada açın.

## Sorun olursa
- **Servis raporu değişti:** takibi iptal edin. Raporun yeni sürümü doğrulanınca yeniden takibe alın.
- **Yanlışlıkla kapatıldı veya iptal edildi:** gerekçe yazıp yeniden açın. Servis raporu değiştiyse yeniden açılamaz.
- **Bu kayıt başka yerde değişti:** **Yeniden yükle** düğmesine basın ve değişikliğinizi tekrar girin.

## İlgili sayfalar
