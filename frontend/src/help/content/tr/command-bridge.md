---
key: command-bridge
title: Komuta köprüsü
roles: [Master, Shore Operations, DPA / HSEQ]
permissions: [directory.read]
related: [departure-signoff, safety-events, master-dashboard, dpa-dashboard]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Komuta köprüsü, Kaptan ile kıyı ekibinin bir gemi için **aynı kayıtlara** bakmasını sağlar: son kararlar, açık emniyet olayları ve aksiyonlar. Bu sürüm yalnız okur; ekran üzerinden mesaj, destek talebi veya onay gönderilmez.

## Kim kullanır
- **Master:** kıyının hangi kayıtları gördüğünü bilmek için.
- **DPA / HSE ve Shore Operations:** bir olay sırasında geminin kayıtlı durumunu izlemek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa tek bir gemi için açılır. Gemi otomatik seçilmez.

## Adım adım
1. Sayfayı açın ve listeden bir gemi seçin. Başka bir gemiye geçmek için **Başka gemi seç** düğmesine basın.
2. **Operasyon** bölümünde kaydedilmiş kalkış ve römorkör kararlarını inceleyin.
3. **Güvence ve emniyet** bölümünde açık olayları ve aksiyonları kontrol edin. Ayrıntı için kaydın adına basın.
4. İşi bitirince sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Bu listede açık kayıt yok:** kaynak okundu ve açık kayıt bulunmadı. Yapılacak iş olmadığını kanıtlamaz.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.
- **Kaynak okunamadı:** liste şu anda gösterilemiyor. Yanındaki kod nedeni belirtir.
- **Bu bilginin kaynağı yapılandırılmadı:** koordinasyon vakası, kıyı desteği, DPA alındı bilgisi ve gemi konumu için ürüne bağlı bir kaynak yoktur.

## Yapamazsınız / dikkat
- Sayfa hiçbir kaydı değiştirmez ve yetki vermez. Listeler hazırlık, emniyet veya göreve uygunluk kararı değildir.
- Acil durumda bu ekranı haberleşme aracı olarak kullanmayın. Şirketinizin acil durum haberleşme prosedürünü uygulayın.
- Kıyıdan bakan bir kullanıcı Kaptanın kararını değiştiremez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
