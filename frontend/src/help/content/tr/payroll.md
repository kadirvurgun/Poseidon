---
key: payroll
title: Aylık hesap pusulaları
roles: [HR, Management]
permissions: [payroll.read, payroll.statement.write, payroll.statement.approve]
related: [wage-scales, payroll-expenses, payroll-allotments, crew-assignments]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bir gemicinin bir gemideki aylık hesabını MLC 2006 Standart A2.2'nin istediği gibi hazırlarsınız: hak edilen ücret, ödenen tutarlar, ek ödemeler ve kullanılan döviz kuru. Başka bir kişi onaylar; gemici sonra **Profilim** sayfasında görür.

## Kim kullanır
- **Hesap yazma yetkisi olan kişi (`payroll.statement.write`):** hesabı hazırlar.
- **Hesap onay yetkisi olan başka bir kişi (`payroll.statement.approve`):** onaylar.
- Ücret verisi için `payroll.read` gerekir. Yalnızca finans ya da İK okuma yetkisi bunu göstermez.

## Başlamadan önce
- Gemi ya da şirket için eksik ay hesabı seçilmiş onaylı bir **Ücret skalası** olsun.
- Gemicinin onaylı iş sözleşmesi ve gemide rütbesi olan bir mürettebat ataması olmalı.
- Başka para birimindeki satırlar için döviz kurunu kaydedin (satın alma döviz kurları, kaynak ve tarihle).

## Adım adım
1. **Yeni**yi, gemiyi, gemiciyi, yılı ve ayı seçin.
2. Fazla mesai, ödenek, prim, avans ve kesintileri şirketin kararlaştırdığı gibi ekleyin.
3. Geri ödenecek onaylı masraf taleplerini işaretleyin. Etkin aile ödemeleri kendiliğinden eklenir.
4. Kaydedin. POSEIDON hak edilen ücreti skala, sözleşmeler ve gemide geçen günlerden hesaplar, her satırı kullanılan kurla gösterir.
5. Onaya gönderin. Başka bir kişi onaylar ya da gerekçeyle geri gönderir.

## Durumlar ne anlama gelir
- **Taslak:** hazırlanıyor; eksik ya da bilinmiyor olabilir.
- **Onay bekliyor:** gönderildi; rakamlar onaydan önce yeniden kontrol edilir.
- **Onaylandı:** ayın hesabı; gemici görür ve içindeki masraf talepleri geri ödendi olarak işaretlenir.
- **Reddedildi, Geri çekildi:** kayıt için saklanır.
- **Bilinmiyor:** bir tutar hesaplanamadı. Her gerekçe listelenir; asla sıfır gösterilmez.

## Yapamazsınız / dikkat
- POSEIDON vergi ya da sosyal güvenlik primi hesaplamaz. Kesintiler girildiği gibi uygulanır. Yasal bordro defteri değildir.
- Kimse kendi ücretini hazırlayamaz ya da onaylayamaz. Onaylayan kişi İK hesap bağlantılarıyla kişi olarak karşılaştırılır: onaylayanın etkin onaylı bağlantısı, her yazarın onaylı bağlantısı olmalı ve hiçbir yazar aynı kişi olamaz.
- Her gemici, gemi ve ay için tek bir açık ya da onaylı hesap olur.
- İçinde bulunulan ay peşin ödenmez: gemici gemideyken bugünden sonraki günler bilinmez (**ay henüz bitmedi**); hesap ancak ay ya da hizmet dönemi bitince gönderilir.
- Aile ödemesi, gemici kaç gemide çalışmış olursa olsun ayda bir kez kesilir: ayın onu taşıyan ilk açık ya da onaylı hesabı onu tutar, diğerleri almaz. O hesap geri çekilir ya da reddedilirse diğer hesabı yeniden kaydedin; aile ödemesini o devralır.
- Onaylı hesabı geri çekmek, onunla geri ödenen masraf taleplerini serbest bırakır; böylece sonraki bir hesap onları geri öder.
- Bilinmeyen tutarı, eksi net tutarı ya da değişmiş dayanağı olan hesap gönderilemez ve onaylanamaz.

## Sorun olursa
- **Bilinmeyen tutar:** listelenen gerekçeyi giderin (skalayı onaylatın, eksik ay hesabını seçin, sözleşmeyi, gemide geçen günleri, rütbeyi ya da kuru kaydedin), sonra yeniden kaydedin.
- **Dayanak değişti:** kaydettikten sonra skala, sözleşmeler, günler, kurlar, aile ödemeleri ya da talepler değişti. Taslağı açıp yeniden kaydedin.
- **Kaydı başka biri değiştirdi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
