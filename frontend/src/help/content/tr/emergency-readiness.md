---
key: emergency-readiness
title: Acil durum hazırlığı
roles: [Master, DPA / HSEQ, Chief Engineer]
permissions: [equipment.read, maintenance.read, defect.read, hse.emergency.read, hse.emergency.write, hse.emergency.approve, hse.emergency.support, hse.emergency.dpa.acknowledge]
related: [asset-reliability, defects, safety-command]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Geminin rol cetvellerini, talimlerini ve kara ofisine yaptığı destek taleplerini tutar; DPA'nın kaptanın son kararını görüp görmediğini gösterir. Kritik ekipmanın bakım ve arıza bilgisini de gösterir.

## Kim kullanır
- **Kaptan:** rol cetveli ve talim hazırlar, kara desteği ister.
- **DPA / HSEQ:** karada yardım edecek kişiyi belirler ve kaptanın kararını gördüğünü bildirir.
- **Onay yetkisi olan ikinci bir kişi:** cetvelleri onaylar, talimleri inceler.
- **Chief Engineer:** kritik ekipmanın kayıtlarını bir arada görür.

## Başlamadan önce
- Ekipman listesi için okuma yetkisi (`equipment.read`) gerekir.
- Cetveller, talimler ve talepler için `hse.emergency.read`, girmek için `hse.emergency.write` gerekir.
- Onay için `hse.emergency.approve`, kara işi için `hse.emergency.support`, alındı bildirimi için `hse.emergency.dpa.acknowledge` gerekir.
- Sonraki talim tarihi için ikinci bir kişinin onayladığı **Talim aralıkları** şirket kuralı gerekir.
- Önce bir gemi seçin. Gemi seçmeden sayfa yalnız gemi listesini gösterir.

## Adım adım
1. Gemiyi seçin.
2. Özeti okuyun: her acil durumun onaylı cetveli, son talimi ve sonraki talimi.
3. **Ekle: Rol cetveli** ile cetvel hazırlayın. Taslak eksik olabilir. Kişileri ve ekipmanı adıyla seçin.
4. İncelemeye gönderin. Başka bir kişi gerekçe yazarak onaylar veya iade eder.
5. Talimi planlayın, sonra **Uygulandı olarak kaydet** ile katılımı, ekipman sonuçlarını, bulguları ve dersleri girin. İncelemeye gönderin.
6. Karadan yardım için **Kara desteği** talebi ekleyin. Ofis bir kişi atar; kişi iş bitince bildirir. Gemi sonucu kabul eder veya iade eder.
7. DPA, kaptanın son kararının altındaki **Teyit et** düğmesine basar.
8. Kritik ekipman listesinden arızayı veya ekipman kartını açın.

## Durumlar ne anlama gelir
- **Kritikliği beyan edilmemiş ekipman uyarısı:** bu ekipmanlar listede yoktur ama kritik olabilir.
- **Onaylı cetvel yok:** bu acil durum için henüz cetvel onaylanmadı.
- **Dikkat gerekiyor:** talim gecikti, hiç yapılmadı, hedeflere tam ulaşılmadı veya kritik bir bulgunun emniyet olayı kapanmadı.
- **Bilinmiyor:** şirket talim aralığı belirlemedi.
- **Cetvel onaylı, talim yapıldı:** onaylı cetvel ve süresi içinde incelenmiş talim var. Geminin hazır olduğu anlamına gelmez. Eski bir cetvelle veya cetvelsiz yapılan talim **Son tatbikat güncel listeyle yapılmadı** olarak görünür. Yalnız katılımcısı olan, tamamlanmış ve sonucu değerlendirilmiş talim sayılır.

## Yapamazsınız / dikkat
- Bu sayfa geminin acil duruma hazır olup olmadığını söylemez ve kalkış değerlendirmesini değiştirmez.
- Cetvelin herhangi bir sürümünü yazan, değiştiren veya gönderen kişi onu onaylayamaz. Talimin lideri talimi inceleyemez. Yanlışlıkla kaydedilen talim veya kalkış bilgisi gerekçeyle geri çekilir; geçmişte kalır.
- Gönderilen kara desteği talebi değiştirilemez. İptal edip yenisini gönderin.
- Alındı bildirimi hiçbir şeyi onaylamaz.

## Sorun olursa
- **Bağlı kayıt kullanılamıyor:** yazılan kişi, ekipman veya kayıt geri çekildi ya da bitti. Yeniden seçip kaydedin.
- **Kararı başka bir kişi vermelidir:** bu kayıt üzerinde çalıştınız. Onay yetkisi olan bir arkadaşınızdan isteyin.
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
