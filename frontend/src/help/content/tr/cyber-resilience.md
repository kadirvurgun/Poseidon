---
key: cyber-resilience
title: Siber dayanıklılık
roles: [Technical Superintendent, Master, Shore Operations]
permissions: [cyber.asset.read, cyber.control.read]
related: [cyber-control, cyber-readiness, digital-assets, cyber-incident]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Görebildiğiniz her geminin yedekten geri dönüş (restore) testlerini tek yerde izlersiniz. **Gemi özeti** her gemi için test gereken sistem sayısını, başarılı, başarısız, süresi geçmiş, testi olmayan, kontrol edilmemiş ve bilinmeyen sistemleri, en yeni test tarihini, sonraki test tarihini ve açık siber vaka sayısını gösterir. **Geri dönüş testleri** tüm gemilerin testlerini ölçülen kurtarma süresi ve veri kaybıyla, hedefleriyle yan yana listeler.

## Kim kullanır
- **Teknik müdür / siber güvenlik sorumlusu:** süresi geçmiş, başarısız veya kontrol bekleyen testleri izler.
- **Kaptan ve gemi zabitleri:** kendi geminin durumunu görür ve satırı açarak geminin siber kontrol ekranına gider.
- **Diğer yetkili kullanıcılar:** listeyi görüntüler ve dışa aktarır.

## Başlamadan önce
- Sayfayı görmek için siber varlık okuma ve siber kontrol okuma yetkisi gerekir. Açık siber vaka sayısı yalnız siber vaka okuma yetkiniz varsa gösterilir.
- Kurtarma süresi hedefi, veri kaybı hedefi ve test periyodu şirket kuralıdır (**Zorunlu siber kontroller ve kurtarma hedefleri**, Parametreler ve sistem tanımları › Şirket kuralları sekmesi). Listeyi bir kişi girer, başka bir kişi onaylar. Onaylı liste yoksa hiçbir hedef veya periyot varsayılmaz.
- Testler bu sayfada kaydedilmez; geminin siber kontrol ekranında kaydedilir ve başka bir kişi tarafından kontrol edilir. **Geri dönüş testleri** görünümündeki **Yeni** gemiyi sorar ve o formu açar.

## Adım adım
1. **Gemi özeti** ile başlayın; durum, inceleme ve gemi filtrelerini kullanın.
2. İncelemek istediğiniz geminin satırını açın: geminin siber kontrol ekranı açılır, testleri orada kaydeder ve kontrol edersiniz.
3. **Geri dönüş testleri** görünümüne geçerek tüm gemilerin testlerini sonuç, kontrol durumu ve gemiye göre süzün.
4. "Sistemin en yeni testi" sütunu, sistemin durumunu belirleyen testi gösterir; daha eski testler geçmiş olarak kalır.
5. Listeyi dışa aktar komutuyla CSV olarak indirin.

## Durumlar ne anlama gelir
- **Yapılandırılmadı:** onaylı zorunlu siber kontroller listesi yok; hedef ve periyot tanımlı değil. İnceleme gerekir; "uygun" anlamına gelmez.
- **Başarısız:** test gereken bir sistemin en yeni testi hedefi aştı veya bütünlük kontrolü başarısız oldu (kontrol edilmeden de).
- **İnceleme gerekli:** test gereken bir sistemin testi yok, süresi geçmiş, henüz kontrol edilmemiş, iade edilmiş veya sonucu bilinmiyor; ya da kritikliği seçilmemiş bir sistem var veya gemide hiç sistem kayıtlı değil.
- **Hedefler karşılandı:** test gereken her sistemin en yeni testi başka bir kişi tarafından kontrol edilmiş, hedefler içinde ve periyot içinde. Klas, bayrak veya emniyet onayı değildir.
- **Test gereken sistem yok:** kayıtlı sistemlerin kritikliği listenin test istediği seviyelerde değil.
- **Süresi geçti:** testin bitişinden bu yana onaylı listedeki periyottan fazla zaman geçmiş.
- **Bilinmiyor:** veri kaybı bilinmiyor, kapsam eksik veya bütünlük kontrol edilmemiş; sıfır veya "uygun" sayılmaz.

## Yapamazsınız / dikkat
- POSEIDON yedek almaz ve geri yükleme yapmaz; testler kişilerin beyanıdır.
- Bu sayfadaki kayıtlar salt okunurdur, kaydedilmiş test düzenlenmez ve silinmez; test kaydı ve kontrolü geminin siber kontrol ekranındadır.
- Açık vaka sayısını görme yetkiniz yoksa "Size görünmüyor" yazar; bu sıfır demek değildir.
- En fazla 500 test gösterilir; daha fazlası varsa sayfa bunu belirtir.

## Sorun olursa
- **Tüm gemiler "Yapılandırılmadı":** zorunlu siber kontroller listesini girin ve başka bir kişiye onaylatın.
- **Okuma yetkiniz yok:** yöneticinizden siber varlık ve siber kontrol okuma yetkisi isteyin.
- **Çevrimdışısınız:** bağlantı gelince yeniden deneyin; gösterilen değerler güncel olmayabilir.

## İlgili sayfalar
