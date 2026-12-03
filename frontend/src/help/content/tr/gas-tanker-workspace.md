---
key: gas-tanker-workspace
title: Gaz tankerleri
roles: [Shore Operations, Master, Technical Superintendent]
permissions: [directory.read]
related: [vessel-type-hub, tanker-workspace, special-ship-profile, certificate-command-center]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa kayıtlı tipi **gaz tankeri** olarak okunan gemileri ve yalnız o gemilerin kalkış kararı, öğle raporu, liman olayı, sertifika ve denetim bulgusu kayıtlarını gösterir.

## Kim kullanır
- **Shore Operations / Technical Superintendent:** bu tipteki gemilere birlikte bakmak için.
- **Master:** kendi gemisinin kayıtlarını tip görünümünde görmek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) gerekir.
- Sayfa yalnız gemileri kapsar; römorkörler listelenmez.
- Operasyon listeleri için ilgili modülün okuma yetkisi ayrıca gerekir.

## Adım adım
1. Sayfayı açın. Tek bir gemiye bakmak için **Gemi** alanından gemi seçin.
2. İlk bölümde gemi listesini kontrol edin.
3. **Hiçbir çalışma alanına uymayan kayıtlı tipler** ve **Gemi tipi okunamayan veya kayıtlı olmayan gemiler** bölümlerinde eksik gemi olup olmadığına bakın.
4. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
5. Sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **En az:** tipi kayıtlı olmayan gemiler vardır; gerçek sayı daha yüksek olabilir.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.

## Yapamazsınız / dikkat
- Gemi yalnız kayıtlı tipindeki sözcüklerle eşleşir; örnek: "gas carrier", "LNG carrier" veya "LPG tanker". Gemi adı, yük veya boyut kullanılmaz.
- **Yük muhafazası ve durumu** için onaylı bir kaynak yoktur; sayfa yük uygunluğu veya emniyet sonucu göstermez.
- Sayfa yalnız okur. Hiçbir kaydı değiştirmez ve yetki vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
