---
key: production-readiness
title: Canlı kullanıma geçiş kontrolü
roles: [Product Owner, Support / Engineering, Tenant Admin]
permissions: [uat.read, pilot.gate.read]
related: [role-uat, pilot-gate, pilot-mode, system-health]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, canlı kullanıma geçmeden önceki kayıtlı açık konuları listeler: kabul bulguları, test oturumları, destek maddeleri ve bildirim servisi. **Geçişi onaylamaz ve sonuç hesaplamaz.**

## Kim kullanır
- **Product Owner:** insan kararından önce nelerin açık olduğunu görmek için.
- **Support / Engineering ve Tenant Admin:** hazır olmayan destek maddelerini bulmak için.

## Başlamadan önce
- Kabul testi okuma (`uat.read`) veya pilot kapısı okuma (`pilot.gate.read`) yetkisi ve şirketin tamamına erişim gerekir.
- Sayfa yalnız, sahibi olan modülde zaten okuyabildiğiniz kayıtları gösterir.

## Adım adım
1. Sayfayı açın. Sayfa şirketin tamamını kapsar; gemi seçmeniz gerekmez.
2. **Açık kabul testi bulguları** bölümünde **Engelleyici** satırlardan başlayın.
3. **Tanık onayı bekleyen test oturumları** bölümünden en eski oturumu açın.
4. **Hazır olmayan destek maddeleri** bölümünde her maddeye bakın. "En az" ifadesi, bazı maddelerin hiç işaretlenmediğini gösterir.
5. Tam inceleme ve insan kararı için pilot kapısı ekranını açın.
6. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
7. Sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Hazır değil:** bir kişi destek maddesini hazır değil olarak işaretlemiştir.
- **GO / NO-GO / Koşullu GO:** bir kişinin kaydettiği karardır. Güncel geçerliliği burada denetlenmez.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.

## Yapamazsınız / dikkat
- Üründe sürüm, yedek veya geri yükleme testi kaydı yoktur. Boş bir liste, sistemin canlı kullanıma geçebileceği anlamına gelmez.
- Sayfa yalnız okur. Hiçbir kaydı değiştirmez ve yetki vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
