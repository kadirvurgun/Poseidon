---
key: management-of-change
title: Değişiklik yönetimi
roles: [DPA / HSEQ, Technical Superintendent, Master]
permissions: [hse.moc.read, hse.moc.write, hse.moc.review, hse.moc.approve, hse.risk.read]
related: [risk-assessment, safety-command, safety-inbox]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bir değişikliği uygulamadan **önce** planlamak, inceletmek ve onaylatmak için kullanılır: ekipman, prosedür, mevzuat, yazılım veya mürettebat düzeni.

## Kim kullanır
- **Hazırlayan:** değişikliği yazar ve incelemeye gönderir (`hse.moc.write`).
- **Teknik, emniyet ve operasyon inceleyenleri:** üç ayrı kişidir (`hse.moc.review`).
- **Onaylayan:** hazırlayan, gönderen ve inceleyenler dışında bir kişidir (`hse.moc.approve`).

## Başlamadan önce
- Önce bir gemi seçin. Gemi seçmeden sayfa yalnız gemi listesini gösterir.
- Gönderebilmek için geminin onaylı bir risk değerlendirmesi gerekir.
- Etkilenen bütün gemiler yetki kapsamınızda olmalıdır.

## Adım adım
1. **Yeni değişiklik** düğmesine basın ve bir değişiklik numarası yazın.
2. Alanları doldurun. Bilmediğiniz alanı boş bırakıp **Taslağı kaydet** diyebilirsiniz.
3. Engelleyen maddeler listesindeki eksikleri tamamlayın.
4. Bir gerekçe yazıp incelemeye gönderin.
5. İnceleyenler kendi inceleme türünü onaylar, iade eder veya reddeder.
6. Üç inceleme tamamlanınca başka bir kişi **Son onay** verir.

## Durumlar ne anlama gelir
- **Taslak / İade edildi:** düzenlenebilir. Düzenleme önceki incelemeleri geçersiz kılar.
- **Onaylandı, uygulanmadı:** plan onaylandı. Hiçbir şey değiştirilmedi.
- **Bağlı risk değerlendirmesi değişti:** incelemedeki değişiklik artık onaylanamaz. İncelemesini henüz yapmamış inceleyen iade eder; üç inceleme de yapıldıysa değişikliği iptal edip yenisini kaydedin.
- **İnceleme gerekli:** bağlı risk değerlendirmesi değişti veya geçici değişikliğin süresi doldu.
- **Kapsamınızın dışında:** etkilenen gemilerin tamamını göremediğiniz için işlem yapamazsınız.

## Yapamazsınız / dikkat
- Hazırlayan veya gönderen kişi inceleme yapamaz ve onay veremez.
- Onay, iş izni değildir ve değişikliği uygulamaz.
- Uygulama, doğrulama, kapatma ve geri alma adımları bu üründe açık değildir.
- İzinlere, izolasyonlara, kişilere ve bariyerlere etkisi hesaplanmaz.
- Süresi dolan geçici değişiklik kendiliğinden uzatılmaz veya geri alınmaz.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
