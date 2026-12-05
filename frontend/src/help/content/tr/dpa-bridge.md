---
key: dpa-bridge
title: DPA köprüsü
roles: [DPA / HSEQ]
permissions: [hse.safety_event.read, hse.risk.read, hse.moc.read]
related: [safety-command, masters-command, departure-signoff]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bağımsız bir kişi veya karada karar bekleyen emniyet adımlarını, kaptanın kayıtlı kalkış kararlarıyla birlikte gösterir.

## Kim kullanır
- **DPA / HSEQ:** sınıflandırma, soruşturma, inceleme, doğrulama ve etkililik adımlarını izlemek için.

## Başlamadan önce
- Emniyet olayı okuma yetkisi (`hse.safety_event.read`) gerekir.
- Önce bir gemi seçin. Gemi seçmeden sayfa yalnız gemi listesini gösterir.
- Her kayıt türü kendi okuma yetkisine bağlıdır. Yetkiniz olmayan kaynak **Erişim gerekli** yazar.

## Adım adım
1. Gemiyi seçin.
2. Sonraki adıma göre kaydı bulun ve referansa basın.
3. Adımı kaydın kendi sayfasında tamamlayın.
4. **Kaptan kararları** bölümünden kalkış kararlarını okuyun.

## Durumlar ne anlama gelir
- **Kaptan kararları:** kaptanın kaydettiği karar. DPA kararı veya onayı değildir.
- **DPA alındı bildirimi:** DPA son kararı gördü. Hiçbir şeyi onaylamaz.
- **Sorumlu ve Doğrulayan:** kişinin hesap rolü; ad gösterilmez.

## Yapamazsınız / dikkat
- Bu sayfa kaptanın kararını değiştirmez ve DPA adına onay kaydetmez.
- **Kara desteği** geminin açık taleplerini, orada yazılan mevki ve operasyona etki ile gösterir. Talepler ve alındı bildirimi acil durum hazırlığı sayfasında kaydedilir.
- Gizli bildirimler bu sayfada gösterilmez ve sayılmaz. Onları yalnız **Olaylar ve ramak kala** sayfasında yetkili kişiler görür.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
