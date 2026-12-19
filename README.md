<p align="center">
  <img src="assets/storm/showcase/blade-storm.jpg" width="100%" alt="Blade Storm — браузер на базе Firefox">
</p>

<p align="center">
  <a href="https://github.com/deni41144/blade-browser/releases/download/v2.3.28/Blade-Storm-Setup-x64.exe"><img src="assets/storm/showcase/download.png" width="346" alt="Скачать Blade Storm для Windows 10 и 11, x64"></a>
</p>
<p align="center">
  <a href="https://github.com/deni41144/blade-browser/releases/download/v2.3.28/Blade-Storm-Setup-x64.exe.sha256">SHA-256</a> · <a href="https://github.com/deni41144/blade-browser/releases/tag/v2.3.28">Релиз</a> · <a href="#update">Установка и Classic</a> · <a href="#english">English</a>
</p>

**Blade Storm** — браузер на базе Firefox. Откройте **B → Пресеты** и выберите, что увидите на новой вкладке: лепестки над «Лунным экспрессом» или дождь в «Маске».

[![Лунный экспресс — новая вкладка с плитками сайтов на фоне ночной станции](assets/storm/rail.jpg)](assets/storm/rail.jpg)

<p align="center">
  <a href="assets/storm/mask.jpg">Маска</a> · <a href="assets/storm/umbra.jpg">Чёрное солнце</a> · <a href="assets/storm/soul.jpg">Проводник</a> · <a href="assets/storm/winter.jpg">Зимняя полоса</a> · <a href="assets/storm/ascii.jpg">ASCII</a>
</p>

## Плитки сайтов

[![Плитки сайтов в стилях «Стекло», «Фотокарточка» и «Билет». Открыть все 11 вариантов](assets/storm/showcase/tiles.jpg)](assets/storm/tiles.jpg)

Сравните [11 стилей](assets/storm/tiles.jpg) на своих сайтах в **B → Плитки**. Чтобы оставить фон и поменять только оформление панели и вкладок, выберите [«Без смены обоев»](assets/storm/presets.jpg).

**B → Ресурсы → Эко** остановит анимацию. Звуки можно отключить отдельно.

<a id="update"></a>

## Установка и обновление

**[Скачать установщик Storm](https://github.com/deni41144/blade-browser/releases/download/v2.3.28/Blade-Storm-Setup-x64.exe)** · Windows 10/11 x64 · 539 МиБ · на диске нужно около 800 МиБ.

Установщик без цифровой подписи. Windows может показать предупреждение.

<details>
<summary>Как проверить файл перед запуском</summary>

Откройте PowerShell в папке загрузок:

~~~powershell
Get-FileHash .\Blade-Storm-Setup-x64.exe -Algorithm SHA256
~~~

Сравните результат с [SHA-256 установщика](https://github.com/deni41144/blade-browser/releases/download/v2.3.28/Blade-Storm-Setup-x64.exe.sha256). Если суммы не совпадают, не запускайте файл.

</details>

**Впервые?** Выберите в [мастере](assets/storm/setup.png) отдельную папку и обои. Запускайте **Blade Storm** через ярлык. Установка только для текущего пользователя.

**Обновление Storm.** Закройте окна Storm и запустите установщик из [Releases](https://github.com/deni41144/blade-browser/releases). Он обновит приложение и штатные обои, сохранив профиль, закладки, настройки и ваши изображения. Автообновления через Classic нет.

**Blade Classic 2.3.x.** Сделайте резервную копию и откройте **B → Обновления → Проверить сейчас**. [Патч 2.3.28](Patches/ReleaseNotes-v2.3.28.md) добавляет ссылку на Storm, но не устанавливает её. Обе версии могут работать рядом. Профили разные: история, пароли, расширения и закладки автоматически не переносятся. Закладки можно перенести через HTML.

<a id="english"></a>

<details>
<summary><strong>English · Download and update</strong></summary>

**[Download Blade Storm](https://github.com/deni41144/blade-browser/releases/download/v2.3.28/Blade-Storm-Setup-x64.exe)** · Windows 10/11 x64 · [SHA-256](https://github.com/deni41144/blade-browser/releases/download/v2.3.28/Blade-Storm-Setup-x64.exe.sha256) · [Release notes](https://github.com/deni41144/blade-browser/releases/tag/v2.3.28)

Blade Storm is a Firefox-based browser. Open **B** to change wallpapers, tiles, tab shapes, sounds and motion. The installer is in Russian and unsigned. Verify the checksum before running it. Choose a separate folder and allow about 800 MiB of free space.

Storm runs alongside Classic without importing its profile. The Classic 2.3.28 update only adds a link to Storm. To update Storm, close it and rerun the latest installer. Your profile, settings and custom wallpapers stay in place.

</details>

---

[Исходники установщика и тесты](StormSetup/README.md) · [Все выпуски](https://github.com/deni41144/blade-browser/releases) · [Лицензия Blade](LICENSE.md) · [Движок Firefox — MPL 2.0](https://www.mozilla.org/MPL/2.0/)

**Denis Bobliksov** — код, интерфейс и темы. Иллюстрации виджетов и обложек — **zxvolfik**, с разрешения автора.

*Blade is an independent project based on Mozilla Firefox. It is not affiliated with or endorsed by Mozilla. Firefox is a trademark of the Mozilla Foundation.*
