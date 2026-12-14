# CultureGuard

Aynı .NET testlerini farklı kültürlerde ayrı süreçlerde çalıştırır. Örneğin `"file".ToUpper()` Türkçe ortamda `FİLE` üretir. Test `FILE` bekliyorsa diğer üç kültürde geçip yalnızca Türkçede kırılabilir.

## Hızlı deneme

.NET 10 SDK kurulu bir ortamda depo kökünden çalıştırın.

```sh
dotnet run --project src/CultureGuard -- samples/CultureGuard.SampleTests --json cultureguard.json
```

Bu örnek özellikle hatalı testler içerir. Çıkış kodu 1 beklenir. Başarılı örnek için `samples/CultureGuard.CultureProbe` kullanın.

## Kendi projeniz

```sh
dotnet run --project src/CultureGuard -- ../Testlerim/Testlerim.csproj -f net8.0 --cultures en-US,tr-TR,de-DE,ar-SA
```

Test projesinin hedeflediği .NET çalışma zamanı da kurulu olmalı. Araç testlerinizi tekrar çalıştırır. Yalnızca güvendiğiniz projelerde ve tekrarlanabilen testlerle kullanın. Raporu paylaşmadan önce yerel dosya yollarını ve hata mesajlarını kontrol edin.

- **0** Bulgusuz koşu. Eşleştirilemeyen başarılı kayıtlar ayrıca gösterilebilir.
- **1** Kültüre bağlı, sürekli veya ikinci koşuda değişen başarısızlık.
- **2** Yapılandırma, derleme veya çalıştırıcı hatası.

Bir testin tek bir kültürde kırılması, sorunun doğrudan ürün kodunda olduğunu kanıtlamaz. Beklenen değeri oluşturan test kodunu da kontrol edin.

[İngilizce kılavuz ve örnekler](README.md) · [MIT lisansı](LICENSE)
