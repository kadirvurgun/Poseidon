---
key: production-home
title: Operasyonel komuta ana sayfası
roles: [Master, Shore Operations]
permissions: [directory.read]
related: [command-center, vessel-dashboard, departure-signoff, today]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa seçili geminin günlük operasyon girişidir. Kaydedilmiş kararları (kalkış, römorkör hazırlık) ve karar bekleyen işleri gösterir, hepsini termine göre tek kuyrukta sıralar.

## Kim kullanır
- **Master:** günün işlerine nereden başlayacağını görmek için.
- **Shore Operations:** bir geminin bekleyen işlerini izlemek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa tek bir gemi için açılır. Gemi otomatik seçilmez.

## Adım adım
1. Sayfayı açın ve listeden bir gemi seçin. Başka bir gemiye geçmek için **Başka gemi seç** düğmesine basın.
2. Önce **İnsan kararı veya onayı bekleyen iş** sayısına bakın.
3. **İş kuyruğu** tablosunda bir kaydın adına basıp sahibi olan ekranı açın.
4. Bölümlerde **Kayıtları göster** satırını açıp kaydedilmiş kararları ve diğer listeleri inceleyin.
5. İşi bitirince sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Bu listede açık kayıt yok:** kaynak okundu ve açık kayıt bulunmadı. Yapılacak iş olmadığını kanıtlamaz.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.
- **Kaynak okunamadı:** liste şu anda gösterilemiyor. Yanındaki kod nedeni belirtir.
- **Kararın geçerlilik penceresi geçti:** karar, yazıldığı zaman aralığı için verilmişti. Yeni kalkış için yeniden kullanılamaz.

## Yapamazsınız / dikkat
- Sayfa hiçbir kaydı değiştirmez ve yetki vermez. Listeler hazırlık, emniyet veya göreve uygunluk kararı değildir.
- Kaydedilmiş bir kalkış kararı, geminin şimdi kalkabileceği anlamına gelmez. Karar [Kalkış hazırlığı ve Kaptan kararı](/app/departure-signoff) ekranında Kaptana aittir.
- Sefer bilgisi için bağlı bir kaynak yoktur; bu bölüm boş değil, yapılandırılmamıştır.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
