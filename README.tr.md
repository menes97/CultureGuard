# CultureGuard

[![Kalite kontrolü](https://sonarcloud.io/api/project_badges/measure?project=menes97_CultureGuard&metric=alert_status)](https://sonarcloud.io/project/overview?id=menes97_CultureGuard) [![Bakım kolaylığı](https://sonarcloud.io/api/project_badges/measure?project=menes97_CultureGuard&metric=sqale_rating)](https://sonarcloud.io/project/overview?id=menes97_CultureGuard) [![Güvenlik](https://sonarcloud.io/api/project_badges/measure?project=menes97_CultureGuard&metric=security_rating)](https://sonarcloud.io/project/overview?id=menes97_CultureGuard)

Aynı .NET testlerini farklı kültürlerde ayrı süreçlerde çalıştırır. Örneğin `"file".ToUpper()` Türkçe ortamda `FİLE` üretir. Test `FILE` bekliyorsa diğer kültürlerde geçip yalnızca Türkçede kırılabilir.

## Ana projelere alınan düzeltmeler

[Humanizer #2039](https://github.com/Humanizr/Humanizer/pull/2039), CultureGuard ile `tr-TR` altında test yaparken ortaya çıkan bir hatayı düzeltti. Humanizer İngilizce kurallarını ilk kez Türkçe ortamda yüklediğinde `"PSEUDOPODIUM".Pluralize()` çağrısı `PSEUDOPODIA` yerine `PSEUDOPODIUMS` döndürüyordu. Sonradan `en-US` ayarına geçmek önbellekteki kuralları değiştirmiyordu.

[Birleşen düzeltmeyle](https://github.com/Humanizr/Humanizer/commit/0f2420becbd59ea41c8f0d8725659f1da5a1260f) yerleşik İngilizce kurallar artık kültürden bağımsız eşleşiyor. Kullanıcının tanımladığı kurallar geçerli kültürü kullanmaya devam ediyor.

- [SmartFormat #552](https://github.com/axuno/SmartFormat/pull/552) ile negatif hizalama ve alt dize parametreleri `ar-SA` altında doğru okunuyor. Yerel eksi işareti bir yön belirteci içerse bile biçim dizgesinde ASCII eksi işareti kullanılabiliyor.
- [SmartFormat #554](https://github.com/axuno/SmartFormat/pull/554) ile `ar-SA` altında argüman ve liste indekslerinde `-0` ilk öğeyi seçiyor ve `-1` geçersiz kabul ediliyor.
- [Cronos #103](https://github.com/HangfireIO/Cronos/pull/103) bir yaz saati testindeki sabit tarih ve saati kültürden bağımsız olarak ayrıştırıyor.
- [DynamicExpresso #384](https://github.com/dynamicexpresso/DynamicExpresso/pull/384) testlerin yerel hata metinlerine ve eksi işaretine bağımlılığını giderdi.
- [iCal.NET #1054](https://github.com/ical-org/ical.net/pull/1054) bir tekrarlayan etkinlik testindeki iCalendar tarih enterpolasyonunu `FormattableString.Invariant` ile sararak test verisinin `th-TH` ve `ar-SA` altında Miladi kalmasını sağladı.
- [libphonenumber-csharp #557](https://github.com/twcclegg/libphonenumber-csharp/pull/557) `MetadataFilter` alan tanımlayıcı küme ve eşlemelerini sıralı karşılaştırmaya geçirerek `th-TH` altında fazladan parantez içeren hatalı girdilerin reddedilmesini sağladı.
- [NCalc #671](https://github.com/ncalc/ncalc/pull/671) (ürün kodu düzeltmesi) `th-TH` altında kaçışlı meta karakterler içeren `LIKE` ifadelerindeki hatayı düzeltti.
- [NCalc #672](https://github.com/ncalc/ncalc/pull/672) (test düzeltmesi) harf büyüklüğü ve Miladi tarih testlerini kültürden bağımsız hale getirdi.
- [IbanNet #469](https://github.com/skwasjer/IbanNet/pull/469) (test düzeltmesi) yerelleştirilmiş istisna mesajı doğrulamalarını düzeltti.
- [RulesEngine #794](https://github.com/microsoft/RulesEngine/pull/794) (test düzeltmesi) test fixture'larındaki kültür bağımlılıklarını giderdi.
- [Markdig #1006](https://github.com/xoofx/markdig/pull/1006) (test düzeltmesi) `ar-SA` altında iki kaynak konumu snapshot testini düzeltti.
- [Serilog #2367](https://github.com/serilog/serilog/pull/2367) ile bakımcı `nblumhardt`, `DateOnly` biçimlendirmesi ve harf büyüklüğü dönüşümüyle ilgili bildirimlerimizi ([#2363](https://github.com/serilog/serilog/issues/2363), [#2364](https://github.com/serilog/serilog/issues/2364), [#2366](https://github.com/serilog/serilog/issues/2366)) giderdi.
- [Handlebars.Net #713](https://github.com/Handlebars-Net/Handlebars.Net/pull/713) aynı Türkçe harf büyüklüğü test düzeltmesini ayrı bir PR olarak birleştirdi (bizim PR [#712](https://github.com/Handlebars-Net/Handlebars.Net/pull/712) birleştirilmeden kapatıldı).

## Ön sürümü kurun

**Tayland takvimi kontrolü.** `0.4.0-preview.1` sürümü varsayılan kültürlere `th-TH` ekler. Tayland'ın standart Budist takviminde `new DateTime(2016, 1, 1).ToString("yyyy-MM-dd")` sonucu `2559-01-01` olur. Miladi tarih bekleyen bir test böylece eksik bir biçim sağlayıcısını ortaya çıkarabilir.

NuGet’teki `0.7.0-preview.1` ön sürümü ve `v0.7.0-preview.1` etiketli GitHub Action varsayılan olarak beş kültür kullanır: `en-US,tr-TR,de-DE,ar-SA,th-TH`. Özel bir liste için `--cultures` verebilirsiniz. Belirttiğiniz liste varsayılanların yerini alır.

.NET 10 SDK ile [CultureGuard 0.7.0-preview.1 paketini NuGet’ten](https://www.nuget.org/packages/CultureGuard/0.7.0-preview.1) kurup güvendiğiniz bir test projesinde çalıştırın.

```sh
dotnet tool install --global CultureGuard --version 0.7.0-preview.1
cultureguard Testlerim/Testlerim.csproj --lang tr
```

Tek seferlik deneme için `dnx CultureGuard@0.7.0-preview.1 Testlerim/Testlerim.csproj --lang tr` komutunu kullanın.

Aracı yalnızca bu klasöre kurmak için `--global` yerine `--tool-path ./tools` kullanın ve `./tools/cultureguard` komutunu çalıştırın.

## Hızlı deneme

.NET 10 SDK kurulu bir ortamda depo kökünden çalıştırın. CLI çıktısı varsayılan olarak İngilizcedir; Türkçe çıktı, yardım ve hata mesajları için `--lang tr` ekleyin (`--lang` test kültürlerini ve JSON sözleşmesini değiştirmez).

```sh
dotnet run --project src/CultureGuard -- samples/CultureGuard.SampleTests --lang tr --json cultureguard.json
```

Bu örnek özellikle hatalı testler içerir. Çıkış kodu 1 beklenir. Başarılı örnek için `samples/CultureGuard.CultureProbe` kullanın.

## Kendi projeniz

```sh
dotnet run --project src/CultureGuard -- ../Testlerim/Testlerim.csproj -f net8.0 --lang tr
```

Test projesinin gerektirdiği .NET SDK (örneğin `global.json` ile sabitlenen sürüm) ve çalışma zamanı kurulu olmalı. Varsayılan olarak `en-US,tr-TR,de-DE,ar-SA,th-TH` kültürleri çalışır. `--cultures` ile verdiğiniz özel liste varsayılanların yerini alır. Araç testlerinizi tekrar çalıştırır. Yalnızca güvendiğiniz projelerde ve tekrarlanabilen testlerle kullanın. Raporu paylaşmadan önce yerel dosya yollarını ve hata mesajlarını kontrol edin.

- **0** Bulgusuz koşu. Eşleştirilemeyen başarılı kayıtlar ayrıca gösterilebilir.
- **1** Kültüre bağlı, sürekli veya ikinci koşuda değişen başarısızlık.
- **2** Yapılandırma, derleme veya çalıştırıcı hatası.

Bir testin tek bir kültürde kırılması, sorunun doğrudan ürün kodunda olduğunu kanıtlamaz. Beklenen değeri oluşturan test kodunu da kontrol edin.

## Yerel NuGet paketi (`0.7.0-preview.1`)

CLI artık standart çıktıya yazılan JSON raporunu, yardım metnini, sürüm bilgisini ve hata mesajlarını asenkron olarak yazıp işlemin tamamlanmasını bekliyor. Sonuç analizinde koleksiyon işlemleri iyileştirildi. Komut seçenekleri, çıkış kodları, JSON şeması ve beş varsayılan kültür değişmedi.

```sh
dotnet pack src/CultureGuard/CultureGuard.csproj -c Release -o artifacts/feed
dotnet tool install CultureGuard --tool-path artifacts/tools --source artifacts/feed --version 0.7.0-preview.1
./artifacts/tools/cultureguard samples/CultureGuard.CultureProbe --lang tr
```

**Eski NUnit projeleri.** Windows’ta NUnit 3.13.3 ile `th-TH` altında testler keşfedilirken `NamespaceTreeBuilder` yığın taşmasına neden oldu. Aynı testleri NUnit 3.14.0 ile çalıştırabildik. Bu hatayı görürseniz NUnit’i güncelleyin veya o projede Tayland kültürünü atlamak için `--cultures en-US,tr-TR,de-DE,ar-SA` kullanın.

## GitHub Action

Depo kökündeki [`action.yml`](https://github.com/menes97/CultureGuard/blob/main/action.yml) bileşik GitHub Action'ı, herkese açık bir NuGet paketine ihtiyaç duymadan `github.action_path` içinden aracı derleyip Windows ve Linux üzerinde `pwsh` ile çalıştırır.

### Yayımlanan `v0.7.0-preview.1`

```yaml
- id: cultureguard
  uses: menes97/CultureGuard@v0.7.0-preview.1
  with:
    project: tests/MyApp.Tests/MyApp.Tests.csproj
    framework: net8.0
```

Varsayılan olarak beş kültür (`en-US,tr-TR,de-DE,ar-SA,th-TH`) çalışır. `cultures` girdisi isteğe bağlıdır ve verildiğinde varsayılanların yerini alır. `v0.7.0-preview.1` sürümünde `outputs.report` üretilen JSON raporunun yolunu verir; CLI çıkış kodları (`0`, `1`, `2`) aynen iş akışına yansıtılır.

### İş özeti ve hata sayısı

Bu özellikler GitHub Action’ın `v0.6.0-preview.1` sürümüyle birlikte gelir.

- **İş özeti** GitHub Actions ekranında sonucu, kültüre bağlı ilk 20 testi ve her liste için en fazla 32 kültürü gösterir. Ayrıntılar JSON raporundadır. Test adları ve girdiler tek satırlık kod olarak gösterilir.
- **`culture-specific-failures`** rapordaki `summary.cultureDependent` sayısını verir. Geçerli rapor yoksa da `0` döner. Başarıyı belirlerken adım sonucuna bakın. Çıkış kodları ve `report` çıktısı korunur.

Testler başarısız olduğunda da sayıyı okumak için `always()` kullanın.

```yaml
- id: cultureguard
  uses: menes97/CultureGuard@v0.7.0-preview.1
  with:
    project: tests/MyApp.Tests/MyApp.Tests.csproj
    framework: net8.0
- if: always()
  shell: pwsh
  run: |
    Write-Output "Kültüre bağlı hata sayısı: $env:COUNT"
  env:
    COUNT: ${{ steps.cultureguard.outputs.culture-specific-failures }}
```

[İngilizce kılavuz ve örnekler](https://github.com/menes97/CultureGuard/blob/main/README.md) · [MIT lisansı](https://github.com/menes97/CultureGuard/blob/main/LICENSE)
