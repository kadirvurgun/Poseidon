---
key: integration-hub
title: Entegrasyon merkezi
roles: [Tenant Admin, Support / Engineering, Regulatory / Assurance]
permissions: [import.read, assurance.inspection.read, audit.read, integration.connector.read, integration.mapping.read]
related: [connector-catalog, integration-mapping, integration-events, industry-assurance]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa başka sistemlerden gelen ve bir kişiyi bekleyen verileri listeler. E-posta ve bildirim sorunlarını, bağlantı tanımlarını ve alan eşlemelerini de gösterir. **Bağlantı durumu göstermez, çünkü bağlantı yoktur.**

## Kim kullanır
- **Tenant Admin ve Support / Engineering:** gönderilemeyen e-postaları ve geciken bildirim servisini bulmak için.
- **Regulatory / Assurance:** inceleme bekleyen denetim aktarımlarını bulmak için.

## Başlamadan önce
- Şu kaynaklardan en az birinin okuma yetkisi gerekir: veri mutabakatı, denetimler, sistem sağlığı veya bağlantı tanımları.
- Sayfa yalnız, sahibi olan modülde zaten okuyabildiğiniz kayıtları gösterir.

## Adım adım
1. Sayfayı açın. Bir gemi seçin veya tüm gemilerde bırakın.
2. **Onay bekleyen mutabakat raporları** bölümünde en eski rapordan başlayın.
3. **İnceleme bekleyen denetim aktarımları** bölümünden denetimi açın.
4. Sayfanızda varsa **Gönderilemeyen davet e-postaları** bölümünde hata kodunu okuyun.
5. **Bağlantı tanımları** ve **Alan eşlemesi tanımları** bölümlerinde hangi metnin taslak olduğuna, hangisinin inceleme beklediğine bakın.
6. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
7. Sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Onay bekliyor:** veri sahibi raporu imzalamamıştır.
- **İnceleme bekliyor:** aktarımı başka bir kişi kabul veya reddetmelidir.
- **Metin onaylandı:** ikinci bir kişi tanımın metnini uygun buldu. Çalışan bir bağlantı değildir.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.

## Yapamazsınız / dikkat
- Üründe bağdaştırıcı, gizli bilgi deposu ve çalışan görev yoktur. Sayfa bir entegrasyonun çalıştığını söyleyemez.
- Sayfa yalnız okur. Hiçbir kaydı değiştirmez ve yetki vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
