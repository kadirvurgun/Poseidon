---
key: wage-scales
title: Ücret skalaları
roles: [HR, Management]
permissions: [payroll.read, payroll.scale.write, payroll.scale.approve]
related: [payroll, position-definitions]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bir gemi ya da şirket için rütbe ve ücret kalemi başına aylık tutarları ve gemide daha az gün geçen bir ayın nasıl sayılacağını kaydedersiniz. Aylık hesaplar onaylı sürümden hesaplanır.

## Kim kullanır
- **Skala yazma yetkisi olan kişi (`payroll.scale.write`):** bir sürüm hazırlar.
- **Skala onay yetkisi olan başka bir kişi (`payroll.scale.approve`):** onaylar.

## Başlamadan önce
- Rakamları şirket içinde kararlaştırın (toplu sözleşme, iş sözleşmeleri). POSEIDON rakam ya da asgari ücret önermez.
- Gemide geçen günlerin ücretini bulabilmesi için mürettebat pozisyonlarının rütbe kodlarını kullanın.

## Adım adım
1. **Yeni**yi ve gemiyi seçin; kendi skalası olmayan tüm gemiler için şirketi seçin.
2. Başlığı, para birimini ve eksik ay hesabını girin:
   - **Takvim günü:** gemideki her gün kendi ayının bir günüdür (Ekim 1/31, Şubat 1/28).
   - **Otuz gün (30/360):** her ay, uzunluğu ne olursa olsun 30 birimdir. 1-29. günler birer birim; 31 günlük ayda 30. gün bir birim, 31. gün hiç; daha kısa ayda son gün 30'a kalan birimleri alır (28 Şubat üç, artık yılda 29 Şubat iki). Gemide geçen tam ay, sözleşmeler ya da rütbeler arasında nasıl bölünürse bölünsün tam olarak aylık tutarı öder.
   - Bölünmüş ayın her parçası, parçaların toplamı aylık tutara tam eşit olacak biçimde yuvarlanır.
3. Her rütbe ve ücret kalemi için bir satır ekleyin. Her rütbenin temel ücreti olmalı.
4. Kaydedin, sonra onaya gönderin. Başka bir kişi onaylar.
5. Onaylı skalayı değiştirmek için **Yeni sürüm**ü seçin. Yeni sürüm onaylanınca eskisinin yerini alır; önceden hazırlanmış hesaplar kullandıkları sürümü korur.

## Durumlar ne anlama gelir
- **Taslak, Onay bekliyor:** henüz yürürlükte değil.
- **Onaylandı:** gemi ya da şirket için yürürlükte.
- **Yerine geçildi, Reddedildi, Geri çekildi:** kayıt için saklanır.

## Yapamazsınız / dikkat
- Skala ancak eksik ay hesabı ve her rütbe için temel ücretle onaya gönderilir.
- Bir sürümü yazan kişi onaylayamaz. Kişiler İK hesap bağlantılarıyla karşılaştırılır.
- Kurgusal örnek skala, biri şirketin kendi rakamlarını kaydedene kadar gönderilemez ve onaylanamaz.
- Tutarlar para biriminin küçük birimine uymalıdır.

## Sorun olursa
- **Açık ya da onaylı skala zaten var:** onu açıp **Yeni sürüm**ü seçin.
- **Çok fazla ondalık:** para biriminin ondalıklarını kullanın (örneğin JPY için hiç).
- **Kaydı başka biri değiştirdi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
