---
key: safety-command
title: Emniyet komuta
roles: [DPA / HSEQ, Master]
permissions: [hse.safety_event.read, hse.safety_event.report, hse.risk.read, hse.moc.read, defect.read]
related: [safety-inbox, dpa-bridge, masters-command]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Gemilerin **bütün açık** emniyet olaylarını, aksiyonlarını, risk değerlendirmelerini, değişikliklerini ve arızalarını sonraki adımlarıyla listeler.

## Kim kullanır
- **DPA / HSEQ ve kaptan:** açık konuların tamamını görmek için.

## Başlamadan önce
- Sayfa yetki kapsamınızdaki bütün gemilerin kayıtlarıyla, **Gemi** sütunlu bir listede açılır. Tek gemi için listenin üstündeki **Gemi** kutusunu kullanın.
- Her kayıt türü kendi okuma yetkisine bağlıdır. Yetkiniz olmayan kaynak **Erişim gerekli** yazar.

## Adım adım
1. Yalnız bir gemiyi görmek istiyorsanız gemiyi seçin.
2. Listenin üstündeki okunamayan kaynak uyarılarını okuyun.
3. **Kaynak** filtresi veya **Ara** kutusuyla kaydı bulun.
4. Satırı açın; kayıt kendi sayfasında açılır.

## Durumlar ne anlama gelir
- **Sıralama:** önce gecikenler, sonra en yakın termin, sonra en eski kayıt. Önem derecesine göre puanlama yoktur.
- **Sorumlu, Doğrulayan, Gereklilik ve Kanıt dosyaları:** emniyet aksiyonundan ve onaylı incelemeden gelir. Kişiler hesap rolleriyle gösterilir. Boş hücre kayıt olmadığı anlamına gelir.
- **Bu üründe tutulmayanlar:** kaydı veya bağlı kaynağı olmayan alanlar. Değerleri bilinmiyor; boş veya sıfır değildir.

## Yapamazsınız / dikkat
- Tek eksiği etki hesabı olan hazır değişiklik bu hesabı bekler; kimsenin sonraki adımı değildir.
- Okunamayan bir kaynak varken liste eksiktir.
- Bu sayfada karar verilmez ve kayıt değiştirilmez.
- Gizli bildirimler bu sayfada gösterilmez ve sayılmaz. Onları yalnız **Olaylar ve ramak kala** sayfasında yetkili kişiler görür.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
