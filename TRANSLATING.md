# Translating Apartment Plan

Apartment Plan includes 22 dictionaries. By default it follows the game language. Open **Options → Apartment Plan → Display → Mod language** to choose another language, including one absent from the game menu. Choose **Use game language** to follow the game again. Unsupported game languages default to English.

The shipped locales are English, Korean, Simplified Chinese, Traditional Chinese, Japanese, Brazilian Portuguese, Spanish, French, German, Russian, Standard Arabic, Egyptian Arabic, Bengali, Hausa, Hindi, Indonesian, Marathi, Nigerian Pidgin, Swahili, Telugu, Urdu and Vietnamese. Arabic, Egyptian Arabic and Urdu read right to left in the planning panels.

## Editing a translation

Use the UTF-8 dictionary in `lang/en-US.json` as the key reference. To contribute another language, copy it to a filename matching the game locale ID and edit the values. Preserve placeholders such as `{current}` and `{maximum}`, asset IDs, and the meaning of warnings and diagnostic consent. Use `ltr` or `rtl` for `AP.TextDirection`. English and Korean are generated from `localization.cjs`; edit other shipped languages directly in `lang`. Register new built-in choices in `src/Locale.cs` and rebuild. The DLL embeds the dictionaries, and the package includes the same files for translation tools.

## External language packs

I18NEveryWhere can read loose translations. Reload translations after editing. Use its Overwrite option to replace built-in entries. When duplicate keys appear in separate packs, check its Restrict setting. Select **Use game language** to follow external translations by game locale. Keep a separate copy of your changes because an update may replace shipped files. Editing a file does not submit it online.
