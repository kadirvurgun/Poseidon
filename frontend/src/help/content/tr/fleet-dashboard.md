---
key: fleet-dashboard
title: Filo genel bakış
roles: [Shore Operations, Technical Superintendent]
permissions: [directory.read]
related: [vessel-dashboard, executive-dashboard, fleet, analytics-reports]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Filo genel bakış her gemiyi bir satırda gösterir: modül göstergeleri, son kalkış kararı ve açık römorkör işleri. Cevapladığı soru şudur: "Hangi gemide hangi açık kayıtlar var?"

## Kim kullanır
- **Shore Operations:** yetkili olduğu gemileri yan yana görmek için.
- **Technical Superintendent:** açık teknik kayıtların hangi gemide olduğunu bulmak için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Yalnız yetkili olduğunuz gemiler okunur.

## Adım adım
1. Sayfayı açın. Üstte verinin hesaplandığı zaman yazar.
2. **Gemi türü** listesinden gemi veya römorkör seçin; tablo daralır.
3. Tabloda gemi adına basın. O geminin [Gemi genel bakış](/app/vessel-dashboard) sayfası açılır.
4. Bir sayıya basın; geminin kaynak listesi açılır.
5. Alttaki bölümlerde her geminin son kalkış kararına ve açık römorkör işlerine bakın.
6. İşi bitirince sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Bu listede açık kayıt yok:** kaynak okundu ve açık kayıt bulunmadı. Yapılacak iş olmadığını kanıtlamaz.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.
- **Kaynak okunamadı:** liste şu anda gösterilemiyor. Yanındaki kod nedeni belirtir.
- **Bilinmiyor:** geminin o modülde kaydı yoktur veya okunamadı. Sıfır demek değildir.
- **Kapsam dışı:** gösterge bu gemi türü için geçerli değildir.

## Yapamazsınız / dikkat
- Sayfa hiçbir kaydı değiştirmez ve yetki vermez. Listeler hazırlık, emniyet veya göreve uygunluk kararı değildir.
- Gemiler koda göre sıralanır. Bu bir başarı sıralaması değildir ve toplam puan hesaplanmaz.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
