---
key: management-of-change
title: Değişiklik yönetimi
roles: [DPA / HSEQ, Technical Superintendent, Master]
permissions: [hse.moc.read, hse.moc.write, hse.moc.review, hse.moc.approve, hse.moc.implement, hse.moc.verify, hse.risk.read]
related: [tenant-configuration, risk-assessment, safety-command, safety-inbox]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bir değişikliği ilk taslaktan sonuna kadar yürütmek için kullanılır: ekipman, prosedür, mevzuat, yazılım veya mürettebat düzeni. Değişikliği siz hazırlarsınız, başka kişiler inceler ve onaylar; gemide yapılan her adım sonradan kaydedilir.

**Etkinin nasıl değerlendirileceğini şirket belirler.** Yöntem, **Parametreler ve sistem tanımları** sayfasının **Şirket kuralları** sekmesinde duran bir şirket kuralıdır. Onaylı yöntem yoksa değişiklik taslak kalır.

## Kim kullanır
- **Hazırlayan:** değişikliği yazar, etkisini değerlendirir ve incelemeye gönderir (`hse.moc.write`).
- **Teknik, emniyet ve operasyon inceleyenleri:** üç ayrı kişidir (`hse.moc.review`).
- **Onaylayan:** başka bir kişidir; değişikliği kapatır ve geri dönüşe de karar verir (`hse.moc.approve`).
- **Uygulayan:** yapılan işi kaydeder (`hse.moc.implement`).
- **Doğrulayan:** sonucu kontrol eder; hazırlayan, gönderen veya uygulayan olamaz (`hse.moc.verify`).

## Başlamadan önce
- Sayfa yetki kapsamınızdaki bütün gemilerin değişiklikleriyle açılır. **Yeni** değişikliğin öncü gemisini sorar.
- Eksiksiz bir taslak için geminin onaylı bir risk değerlendirmesi de gerekir.
- Etkilenen bütün gemiler yetki kapsamınızda olmalıdır.

## Adım adım
1. Bir değişikliği okumak için satıra basın. Satır komutları **Düzenle** ve gerekçeli iptal işlemini yalnız durum izin verdiğinde sunar. Yeni kayıt için **Yeni** düğmesine basın, öncü gemiyi seçin ve bir değişiklik numarası yazın.
2. Alanları doldurun. Bilmediğiniz alanı boş bırakıp **Taslağı kaydet** diyebilirsiniz.
3. **Etki değerlendirmesini kaydet** bölümünü açın ve şirket yöntemindeki her soruyu yanıtlayın. Bilinmiyor yanıtı verebilirsiniz; değerlendirme o zaman tamamlanmamış sayılır.
4. Engelleyen maddeleri tamamlayıp **İncelemeye gönder** düğmesine basın. Önce üç inceleyen karar verir, sonra başka bir kişi **Son onay** verir.
5. Onaylanan süre başlayınca **Kaydedilen adımlar** bölümünde **Uygulamayı başlat** adımını seçin; iş emrini veya planı yazın.
6. Her sonuç için **Yapılan işi kaydet** adımını kullanın: saat, hedef durumlar ve kanıt referansları.
7. **Doğrulamaya gönder** adımını seçin ve her ölçütü yanıtlayın.
8. Doğrulayan sonucu kaydeder. Sonuç olumluysa onaylayan **Değişikliği kapat** adımını seçer.
9. Geri dönmek için **Geri dönüş iste** adımını seçin ve etkiyi yeniden değerlendirin. Onaylayan karar verir, iş kaydedilir, doğrulayan önceki durumu kontrol eder.

## Durumlar ne anlama gelir
- **Taslak / İade edildi:** düzenlenebilir. Düzenleme önceki incelemeleri ve etki değerlendirmesini geçersiz kılar.
- **Etki değerlendirmesi yok veya tamamlanmamış:** etki bilinmiyor. Kimse gönderemez ve onaylayamaz.
- **Onaylandı, uygulanmadı:** plan onaylandı. Hiçbir şey değiştirilmedi.
- **Uygulandı, doğrulanmadı:** iş kaydedildi; sonucu henüz kimse doğrulamadı.
- **İnceleme gerekli:** bağlı risk değerlendirmesi değişti, geçici değişikliğin süresi doldu veya geri dönüş istendi.
- **Kapsamınızın dışında:** etkilenen gemilerin tamamını göremediğiniz için işlem yapamazsınız.

## Yapamazsınız / dikkat
- "Şirketçe tanımlı" ifadesi uzman onayı, klas kuruluşu veya bayrak devleti kabulü değildir.
- Değişikliği herhangi bir zamanda hazırlayan veya gönderen kişi onu inceleyemez, onaylayamaz ve doğrulayamaz.
- Onay, iş izni değildir. Ürün adımları kaydeder; gemide hiçbir şeyi değiştirmez.
- Karşılanmayan veya bilinmeyen bir ölçüt, karşılandı olarak doğrulanamaz. Yapılan işi kaydedilmemiş bir değişiklik de doğrulanamaz.
- Bağlı risk değerlendirmesi gönderimden sonra değişirse değişiklik artık onaylanamaz ve başlatılamaz.
- Süresi dolan geçici değişiklik kendiliğinden uzatılmaz veya geri alınmaz. Artık doğrulanamaz ve kapatılamaz; **Geri dönüş iste**'yi seçin. Bağlı risk değerlendirmesi değiştiğinde de aynısı geçerlidir.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
