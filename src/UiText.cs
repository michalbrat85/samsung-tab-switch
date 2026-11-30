using System;
using System.Globalization;
using System.IO;
using System.Security;

namespace SamsungTabSwitch
{
    internal sealed class UiText
    {
        private readonly string preferenceFile;
        internal bool IsSlovak { get; private set; }

        internal UiText(string preferenceFile)
        {
            this.preferenceFile = preferenceFile;
            IsSlovak = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "sk";
            try
            {
                string saved = File.ReadAllText(preferenceFile).Trim();
                if (saved == "sk" || saved == "en") IsSlovak = saved == "sk";
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
        }

        internal bool SetLanguage(bool slovak)
        {
            IsSlovak = slovak;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(preferenceFile));
                File.WriteAllText(preferenceFile, slovak ? "sk" : "en");
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (SecurityException) { return false; }
        }

        internal string Enabled { get { return IsSlovak ? "Zapnuté" : "Enabled"; } }
        internal string Startup { get { return IsSlovak ? "Spúšťať po prihlásení" : "Start at sign-in"; } }
        internal string Language { get { return IsSlovak ? "Jazyk" : "Language"; } }
        internal string Exit { get { return IsSlovak ? "Ukončiť" : "Exit"; } }
        internal string Prepare { get { return IsSlovak ? "Pripraviť náhľady kariet" : "Prepare tab previews"; } }
        internal string StopPreparing { get { return IsSlovak ? "Zastaviť prípravu náhľadov" : "Stop preparing previews"; } }
        internal string CurrentTab { get { return IsSlovak ? "Zobrazená karta" : "Current tab"; } }
        internal string UntitledTab { get { return IsSlovak ? "Karta bez názvu" : "Untitled tab"; } }
        internal string EnergySaver { get { return IsSlovak
            ? "Príprava náhľadov je pozastavená v režime šetrenia energie."
            : "Preview preparation is paused while Energy saver is on."; } }
        internal string StartupDenied { get { return IsSlovak
            ? "Windows nepovolil zmeniť nastavenie spúšťania."
            : "Windows could not change the sign-in setting."; } }
        internal string LanguageNotSaved { get { return IsSlovak
            ? "Jazyk platí pre toto spustenie. Nastavenie sa nepodarilo uložiť."
            : "The language has changed for this session. The preference could not be saved."; } }

        internal string DetectedTabs(int count)
        {
            return string.Format(IsSlovak ? "Rozpoznané karty Samsungu: {0}" : "Samsung tabs detected: {0}", count);
        }

        internal string PreviewsReady(int ready, int total)
        {
            return string.Format(IsSlovak ? "Pripravené náhľady: {0} z {1}." : "Previews ready: {0} of {1}.", ready, total);
        }

        internal string LaunchError(int code)
        {
            return string.Format(IsSlovak ? "Prepínač sa nepodarilo spustiť (chyba Windows {0})."
                : "The switcher could not start (Windows error {0}).", code);
        }
    }
}
