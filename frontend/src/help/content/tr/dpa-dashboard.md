---
key: dpa-dashboard
title: DPA panosu
roles: [DPA / HSEQ]
permissions: [directory.read]
related: [safety-events, command-bridge, document-compare, audit-ready]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
DPA panosu emniyet ekibinin işlerini gösterir: triyaj bekleyen olaylar, karar bekleyen soruşturmalar ve açık aksiyonlar. Son kalkış kararları da bilgi için listelenir.

## Kim kullanır
- **DPA / HSE:** gemilerden gelen bildirimleri gecikmeden ele almak için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Yalnız yetkili olduğunuz gemiler okunur.

## Adım adım
1. Sayfayı açın. Üstte verinin hesaplandığı zaman yazar.
2. **Triyaj bekleyen emniyet olayları** bölümünde kaydın adına basıp olayı [Olaylar ve ramak kala](/app/safety-events) ekranında değerlendirin.
3. **Karar bekleyen olay soruşturmaları** bölümünü inceleyin.
4. **Açık emniyet aksiyonları** bölümünde **Gecikmiş** etiketli kayıtları takip edin.
5. İşi bitirince sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Bu listede açık kayıt yok:** kaynak okundu ve açık kayıt bulunmadı. Yapılacak iş olmadığını kanıtlamaz.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.
- **Kaynak okunamadı:** liste şu anda gösterilemiyor. Yanındaki kod nedeni belirtir.
- **Değerlendirilmedi:** olayın önem derecesi henüz bir insan tarafından belirlenmedi. Düşük demek değildir.

## Yapamazsınız / dikkat
- Sayfa hiçbir kaydı değiştirmez ve yetki vermez. Listeler hazırlık, emniyet veya göreve uygunluk kararı değildir.
- DPA alındı bilgisi için bağlı bir kaynak yoktur. Bildirimin ulaştığını bu ekrandan varsaymayın.
- Anonim bildirimlerde bildiren kişi gösterilmez ve tahmin edilmemelidir.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
