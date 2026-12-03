---
key: watch-handover
title: Vardiya devri
roles: [Master, Chief Officer, Chief Engineer]
permissions: [directory.read]
related: [operations-workspace, deck-daily-log, engine-daily-log, watchkeeping]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Vardiya devri sayfası güverte ve makine jurnallerine yazılan **devir notlarını** son kayıttan başlayarak gösterir. Devralan kişi önceki vardiyaların notlarını tek yerde okur.

## Kim kullanır
- **Master ve Chief Officer:** güverte devir notlarını gözden geçirmek için.
- **Chief Engineer:** makine devir notlarını gözden geçirmek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa yalnız gemileri kapsar; römorkörler listelenmez.

## Adım adım
1. Sayfayı açın ve listeden bir gemi seçin. Gemi otomatik seçilmez.
2. Notun tarihine ve vardiya dönemine bakın.
3. **Metin burada kısaltıldı** uyarısı varsa kaydı açıp notun tamamını okuyun.
4. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
5. Sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Beyan edildi:** değer bir jurnal veya kayda yazılmıştır; doğrulanmamıştır.
- **Kayıt okunamadı:** jurnal alanları çözülemedi; kaydı sahibi olan ekranda açın.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.

## Yapamazsınız / dikkat
- Devir notu, iki zabitin kabul ettiği bir vardiya devri değildir. Üründe devralan zabitin kabul kaydı yoktur.
- Vardiya devrini gemideki usule göre yapın; bu sayfa devri tamamlamaz.
- Sayfa yalnız okur. Hiçbir kaydı değiştirmez ve yetki vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
