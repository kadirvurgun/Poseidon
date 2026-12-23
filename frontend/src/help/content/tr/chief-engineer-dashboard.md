---
key: chief-engineer-dashboard
title: Başmühendis panosu
roles: [Chief Engineer, Technical Superintendent]
permissions: [directory.read]
related: [pms-command-center, maintenance-history, defects, critical-spares]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Başmühendis panosu seçili geminin teknik işlerini gösterir: geciken kritik bakımlar, açık iş emirleri, arıza uyarıları, kritik yedek parça eksikleri, servis raporları, erteleme istekleri ve makine jurnali incelemeleri.

## Kim kullanır
- **Chief Engineer:** günün bakım ve inceleme işlerini planlamak için.
- **Technical Superintendent:** geminin teknik iş yükünü izlemek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa tek bir gemi için açılır. Gemi otomatik seçilmez.

## Adım adım
1. Sayfayı açın ve listeden bir gemi seçin. Başka bir gemiye geçmek için **Başka gemi seç** düğmesine basın.
2. Önce geciken kritik bakım ve arıza bölümlerine bakın.
3. Kaydın adına basın; planı, arızayı veya iş emrini kendi ekranında işleyin.
4. **Doğrulama bekleyen servis raporları** ve **Karar bekleyen bakım ertelemeleri** bölümlerini inceleyin.
5. **İnceleme kaydı olmayan makine jurnalleri** bölümünden jurnali açıp incelemenizi kaydedin.
6. İşi bitirince sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Bu listede açık kayıt yok:** kaynak okundu ve açık kayıt bulunmadı. Yapılacak iş olmadığını kanıtlamaz.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.
- **Kaynak okunamadı:** liste şu anda gösterilemiyor. Yanındaki kod nedeni belirtir.
- **Kaynak güncelliği etiketi:** bakım kaynağı eski veya güncelliği bilinmiyorsa satırda yazar. Sayaç ve kayıtları kontrol edin.

## Yapamazsınız / dikkat
- Sayfa hiçbir kaydı değiştirmez ve yetki vermez. Listeler hazırlık, emniyet veya göreve uygunluk kararı değildir.
- Pano bir ekipmanın çalışır durumda olduğunu söylemez. Bir işin kapanması ancak kendi ekranında, kanıtla yapılır.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
