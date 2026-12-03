---
key: executive-dashboard
title: Yönetim panosu
roles: [Shore Operations, Technical Superintendent, Master]
permissions: [directory.read]
related: [analytics-reports, metric-catalog, today, fleet]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Yönetim panosu, operasyon kayıtlarından **sunucuda hesaplanan** sayıları tek ekranda gösterir. Cevapladığı soru şudur: "Yetkim olan gemilerde kaç açık arıza, iş emri, kritik stok, sertifika, emniyet ve römorkör işi var ve kayıtları nerede?" Sayfa bir hazırlık, uygunluk veya performans kararı değildir; hedef değer ve sıralama içermez.

## Kim kullanır
- **Shore Operations / Technical Superintendent:** yetkili olduğu gemilerdeki açık işleri birlikte görmek için.
- **Master:** kendi gemisinin sayılarını görüp kaynak listeye gitmek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve en az bir göstergenin modül okuma yetkisi gerekir. Yetkiniz olmayan göstergeler listede yer almaz.
- Yalnız yetkiniz olan gemiler hesaba katılır.

## Adım adım
1. Sayfayı açın. Her kutuda bir gösterge, değeri ve okunan gemi sayısı yazar.
2. Bir kutuda **Gemilere göre göster** düğmesine basın. Alttaki grafik o göstergeyi gemi gemi gösterir.
3. Grafikte veya **Gemilere göre tüm göstergeler** tablosunda bir değere basın. O geminin kaynak listesi açılır.
4. Tek bir gemiye bakmak için **Gemi** listesinden seçim yapın. Kutulardaki **Kaynak listesini aç** düğmesi doğrudan kayıtlara götürür.
5. Filo görünümüne dönmek için **Tüm gemiler** düğmesine, veriyi tazelemek için **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Sayı:** kapsamdaki tüm gemilerin kayıtları okundu ve sayıldı.
- **En az … / Kısmi veri:** bazı gemiler veya kayıtlar sayılamadı. Gerçek sayı daha yüksek olabilir; nedeni kutuda yazar.
- **Bilinmiyor:** değer hesaplanamadı. Örneğin geminin o modülde hiç kaydı yoktur. Bu, sıfır demek değildir.
- **Kapsam dışı:** gösterge bu gemi türü için geçerli değildir. Römorkör işleri yalnız römorkörlerde sayılır.

## Yapamazsınız / dikkat
- Sayfa hiçbir kaydı değiştirmez; yalnız okur.
- Sayılar beyan edilen kayıtlara dayanır. Bir sayının düşük olması geminin sorunsuz olduğunu kanıtlamaz.
- Gemiler koda göre sıralanır; başarı sıralaması değildir. Kişi bazında gösterge yoktur.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklenmeyen sayı:** kaynak listeyi açıp kayıtları ilgili sorumlu ile inceleyin. Tanımı [Gösterge kataloğu](/app/metric-catalog) sayfasında bulabilirsiniz.

## İlgili sayfalar
