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
Bir değişikliği uygulamadan **önce** hazırlamak için kullanılır: ekipman, prosedür, mevzuat, yazılım veya mürettebat düzeni.

**Bu sürümde gönderme ve onay kapalıdır.** Sistemin önce izinlere, operasyonlara, izolasyonlara, kişilere ve bariyerlere etkiyi hesaplaması gerekir. Bu hesap henüz kullanılamıyor. Taslak oluşturabilir, düzenleyebilir, listeleyebilir ve iptal edebilirsiniz.

## Kim kullanır
- **Hazırlayan:** değişikliği yazar ve incelemeye gönderir (`hse.moc.write`).
- **Teknik, emniyet ve operasyon inceleyenleri:** üç ayrı kişidir (`hse.moc.review`).
- **Onaylayan:** hazırlayan, gönderen ve inceleyenler dışında bir kişidir (`hse.moc.approve`).

## Başlamadan önce
- Önce bir gemi seçin. Gemi seçmeden sayfa yalnız gemi listesini gösterir.
- Eksiksiz bir taslak için geminin onaylı bir risk değerlendirmesi de gerekir.
- Etkilenen bütün gemiler yetki kapsamınızda olmalıdır.

## Adım adım
1. **Yeni değişiklik** düğmesine basın ve bir değişiklik numarası yazın.
2. Alanları doldurun. Bilmediğiniz alanı boş bırakıp **Taslağı kaydet** diyebilirsiniz.
3. Engelleyen maddeler listesindeki eksikleri tamamlayın. **Etki hesabı henüz kullanılamıyor** maddesi listede kalır; kimse kaldıramaz.
4. Taslağı saklayın. Hesap yokken gönderme düğmesi görünmez.
5. Taslaktan vazgeçerseniz bir gerekçe yazıp **Değişikliği iptal et** düğmesine basın.
6. Gönderme açıldığında önce üç inceleyen karar verir, sonra başka bir kişi **Son onay** verir.

## Durumlar ne anlama gelir
- **Taslak / İade edildi:** düzenlenebilir. Düzenleme önceki incelemeleri geçersiz kılar.
- **Etki hesabı henüz kullanılamıyor:** etki bilinmiyor. Kimse gönderemez ve onaylayamaz; bu sayfadaki hiçbir seçim bunu değiştirmez.
- **Onaylandı, uygulanmadı:** plan onaylandı. Hiçbir şey değiştirilmedi.
- **Bağlı risk değerlendirmesi değişti:** incelemedeki değişiklik artık onaylanamaz. İncelemesini henüz yapmamış inceleyen iade eder; üç inceleme de yapıldıysa değişikliği iptal edip yenisini kaydedin.
- **İnceleme gerekli:** bağlı risk değerlendirmesi değişti veya geçici değişikliğin süresi doldu.
- **Kapsamınızın dışında:** etkilenen gemilerin tamamını göremediğiniz için işlem yapamazsınız.

## Yapamazsınız / dikkat
- Değişikliği herhangi bir zamanda hazırlayan veya gönderen kişi, sonraki turlarda da inceleme yapamaz ve onay veremez.
- Onay, iş izni değildir ve değişikliği uygulamaz.
- Uygulama, doğrulama, kapatma ve geri alma adımları bu üründe açık değildir.
- İzinlere, izolasyonlara, kişilere ve bariyerlere etkisi hesaplanmaz.
- Süresi dolan geçici değişiklik kendiliğinden uzatılmaz veya geri alınmaz.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
