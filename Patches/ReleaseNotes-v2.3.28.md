Классическая Blade 2.3.28 добавляет ссылку на Storm в меню B → Обновления. Установка Storm добровольная, с отдельным профилем.

## [Скачать Blade Storm для Windows 10 / 11 x64](https://github.com/deni41144/blade-browser/releases/download/v2.3.28/Blade-Storm-Setup-x64.exe)

[Контрольная сумма установщика](https://github.com/deni41144/blade-browser/releases/download/v2.3.28/Blade-Storm-Setup-x64.exe.sha256) · [Снимки и инструкция](https://github.com/deni41144/blade-browser#update)

В мастере выберите один из шести фонов. В меню B доступны 11 видов плиток, 5 форм вкладок, 24 материала, ASCII, погода и звуковые профили. Установщик без цифровой подписи издателя.

**Чёткие обои.** Четыре встроенных фона — «Лунный экспресс», «Маска», «Чёрное солнце» и «Проводник» — пересобраны из отдельных иллюстраций в 2880 × 1620.

![Четыре обновлённых фона](https://raw.githubusercontent.com/deni41144/blade-browser/main/assets/storm/mask.jpg)

**Уже используете классическую Blade?** В меню B откройте «Обновления» → «Проверить сейчас». Подтвердите обновление и дождитесь перезапуска. Патч 2.3.28 добавляет ссылку на эту страницу. Он не заменяет движок и не устанавливает Storm. Перед обновлением сохраните резервную копию, особенно если меняли файлы оформления вручную.

**Распакованный движок.** В ZIP-патч добавлен исправленный скрипт обновления: если у установленной сборки нет `browser\omni.ja`, но патч закреплённых плиток уже встроен в файлы движка, обновление продолжается без перепаковки архива. Если ваша Blade 2.3.27 уже показывала ошибку про `browser\omni.ja`, замените `chrome\resources\blade-apply-update.ps1` исправленной версией из архива перед повтором обновления.

**Storm** устанавливается рядом с классической Blade. Закладки и другие данные не копируются автоматически. Запускайте её через ярлык Blade Storm. Обновления классической ветки к ней не применяются. Если Storm уже установлена, закройте её окна и повторно запустите новый установщик: приложение и штатные обои обновятся, а профиль, закладки, настройки и пользовательские картинки сохранятся.

**English:** The installer is unsigned. Rerunning the latest installer updates Storm and its built-in wallpapers while preserving the existing profile, settings and custom wallpapers.

**English:** [Install Storm for Windows x64](https://github.com/deni41144/blade-browser/releases/download/v2.3.28/Blade-Storm-Setup-x64.exe) with its own profile, or update classic Blade to 2.3.28 from the B menu. The classic ZIP adds a link to Storm and does not migrate your browser.
