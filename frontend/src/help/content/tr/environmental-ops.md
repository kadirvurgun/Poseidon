---
key: environmental-ops
title: Çevre operasyonları
roles: [Master, Chief Engineer, DPA / HSEQ]
permissions: [directory.read]
related: [operations-workspace, engine-daily-log, fuel-bunker-log, safety-events]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Çevre operasyonları sayfası makine jurnalindeki sintine, slaç ve çevre kontrolü bilgilerini, güverte jurnalindeki balast faaliyetini, yakıt kayıtlarını ve açık çevre olaylarını gösterir.

## Kim kullanır
- **Chief Engineer:** jurnallerde yazan çevre bilgilerini gözden geçirmek için.
- **Master ve DPA / HSEQ:** açık çevre olaylarını izlemek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa yalnız gemileri kapsar; römorkörler listelenmez.

## Adım adım
1. Sayfayı açın ve listeden bir gemi seçin. Gemi otomatik seçilmez.
2. Makine jurnali bölümünde **inceleme gerekli** veya **dikkat** beyan edilen kayıtları bulun.
3. Açık çevre olaylarını emniyet olayları ekranında takip edin.
4. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
5. Sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Beyan edildi:** değer bir jurnal veya kayda yazılmıştır; doğrulanmamıştır.
- **Bu bilgiyi içeren kayıt yok:** jurnaller okundu, ancak bu alanlar doldurulmamış.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.

## Yapamazsınız / dikkat
- Sayfa yağ kayıt defteri, çöp kayıt defteri veya balast kayıt defterinin yerine geçmez.
- Deşarj izni, özel alan kontrolü veya limit hesabı yapılmaz.
- Sayfa yalnız okur. Hiçbir kaydı değiştirmez ve yetki vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
