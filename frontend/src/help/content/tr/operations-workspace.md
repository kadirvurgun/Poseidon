---
key: operations-workspace
title: Operasyon çalışma alanı
roles: [Master, Shore Operations]
permissions: [directory.read]
related: [ship-operations, voyage-live, departure-signoff, noon-report]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Operasyon çalışma alanı gemi operasyon modülünün giriş sayfasıdır. Kalkış kararlarını, incelenmemiş jurnalleri, kesinleşmemiş liman kayıtlarını ve açık duruşları gösterir. Sefer, varış, çevre, COLREG ve vardiya devri sayfalarına buradan geçilir.

## Kim kullanır
- **Master:** gemisinde bekleyen operasyon işini görmek için.
- **Shore Operations / Vessel Management:** birden çok gemide bekleyen işi görmek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa yalnız gemileri kapsar; römorkörler listelenmez.

## Adım adım
1. Sayfa, görebildiğiniz tüm gemilerin sefer kayıtlarını listeler. Tek bir gemiye bakmak için listenin üstündeki **Gemi** alanını kullanın.
2. İş kuyruğunda en üstteki kayıttan başlayın.
3. Ayrıntı için **İlgili ekranlar** bölümünden çalışma sayfasına geçin.
4. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
5. Sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **İnceleme kaydı yok:** jurnalin son hâli için inceleme kaydedilmemiştir.
- **Gönderilmedi:** duruş kaydı taslaktır; incelemeye gönderilmemiştir.
- **Beyan edildi:** değer bir jurnal veya kayda yazılmıştır; doğrulanmamıştır.

## Yapamazsınız / dikkat
- Gemi seçmezseniz öğle raporu ve kalkış kararı listelerinde her geminin yalnız son kaydı görünür.
- Operasyon planı ve izni için kayıt yoktur; sayfa bir operasyona izin vermez.
- Sayfa yalnız okur. Hiçbir kaydı değiştirmez ve yetki vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
