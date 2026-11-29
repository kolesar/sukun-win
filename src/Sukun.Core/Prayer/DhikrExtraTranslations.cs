namespace Sukun.Core.Prayer;

/// <summary>
/// Dhikr meanings for the app languages that were added after the original library. Keeping these
/// in one table makes the language coverage auditable: every supported app language except Arabic
/// has a meaning, and Arabic intentionally returns <c>null</c> so the overlay shows the Arabic
/// script alone.
/// </summary>
internal static class DhikrExtraTranslations
{
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> ById { get; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)
        {
            ["subhanallah-bihamdihi-azim"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sl"] = "Slava Allahu in hvala Njemu; slava Allahu, Veličanstvenemu.",
                ["mk"] = "Слава на Аллах и благодарност Нему; слава на Аллах, Величествениот.",
                ["sq"] = "Lavdi Allahut dhe falënderim Atij; lavdi Allahut, të Madhërishmit.",
                ["ur"] = "اللہ کی سب تعریف اور اُس کی حمد ہے؛ اللہ پاک ہے، عظمت والا۔",
            },
            ["astaghfirullah-al-azim"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sl"] = "Prosim Allaha, Veličanstvenega, za odpuščanje in se kesam pred Njim.",
                ["mk"] = "Барам прошка од Аллах, Величествениот, и се каам пред Него.",
                ["sq"] = "Kërkoj falje nga Allahu, i Madhërishmi, dhe pendohem para Tij.",
                ["ur"] = "میں اللہ عظمت والے سے بخشش مانگتا ہوں اور اُس کی طرف رجوع کرتا ہوں۔",
            },
            ["alhamdulillah-ala-kulli-hal"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sl"] = "Hvala Allahu v vsakem položaju.",
                ["mk"] = "Благодарност му припаѓа на Аллах во секоја состојба.",
                ["sq"] = "Të gjitha falënderimet i takojnë Allahut në çdo gjendje.",
                ["ur"] = "ہر حال میں تمام تعریف اللہ کے لیے ہے۔",
            },
            ["la-hawla-wa-la-quwwata"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sl"] = "Nobena moč in nobena sila ni brez Allaha.",
                ["mk"] = "Нема моќ ни сила освен со Аллах.",
                ["sq"] = "Nuk ka fuqi as forcë përveç me Allahun.",
                ["ur"] = "اللہ کے سوا کوئی طاقت اور قوت نہیں۔",
            },
            ["baqiyat-as-salihat"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sl"] = "Slava Allahu, hvala Allahu, ni božanstva razen Allaha in Allah je največji.",
                ["mk"] = "Слава на Аллах, благодарност на Аллах, нема божество освен Аллах и Аллах е најголем.",
                ["sq"] = "Lavdi Allahut, falënderim Allahut, nuk ka hyjni përveç Allahut dhe Allahu është më i madhi.",
                ["ur"] = "اللہ پاک ہے، سب تعریف اللہ کے لیے ہے، اللہ کے سوا کوئی معبود نہیں اور اللہ سب سے بڑا ہے۔",
            },
            ["hasbunallah"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sl"] = "Allah nam zadostuje in On je najboljši zaupnik.",
                ["mk"] = "Доволен ни е Аллах и Тој е најдобриот заштитник.",
                ["sq"] = "Na mjafton Allahu dhe Ai është mbrojtësi më i mirë.",
                ["ur"] = "ہمارے لیے اللہ کافی ہے اور وہ بہترین کارساز ہے۔",
            },
            ["salawat-ibrahimi-short"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sl"] = "O Allah, pošlji mir in blagoslov na našega preroka Mohameda.",
                ["mk"] = "Аллах, испрати мир и благослов на нашиот пратеник Мухамед.",
                ["sq"] = "O Allah, dërgo paqe dhe bekim mbi Profetin tonë Muhamed.",
                ["ur"] = "اے اللہ، ہمارے نبی محمد پر درود و سلام نازل فرما۔",
            },
            ["ya-hayyu-ya-qayyum"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sl"] = "O Živi, o Vzdrževalec vsega, po Tvojem usmiljenju prosim pomoči.",
                ["mk"] = "О Жив, о Одржувачу, со Твојата милост барам помош.",
                ["sq"] = "O i Gjalli, o Mbajtësi, me mëshirën Tënde kërkoj ndihmë.",
                ["ur"] = "اے زندہ، اے قائم رکھنے والے، تیری رحمت سے میں مدد مانگتا ہوں۔",
            },
            ["la-ilaha-illallah-wahdahu"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sl"] = "Ni božanstva razen Allaha samega, brez partnerja; Njegova je oblast in hvala, in On je vsemogočen.",
                ["mk"] = "Нема божество освен Аллах Единствениот, без содружник; Негова е власта и благодарноста, и Тој е семоќен.",
                ["sq"] = "Nuk ka hyjni përveç Allahut të Vetëm, pa shok; Atij i takon sundimi dhe lavdia, dhe Ai është i gjithëfuqishëm.",
                ["ur"] = "اللہ کے سوا کوئی معبود نہیں، وہ اکیلا ہے، اُس کا کوئی شریک نہیں؛ اُسی کے لیے بادشاہت اور تعریف ہے، اور وہ ہر چیز پر قادر ہے۔",
            },
            ["subhanaka-allahumma"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sl"] = "Slava Tebi, o Allah, in hvala Tebi. Pričujem, da ni božanstva razen Tebe; prosim Te za odpuščanje in se kesam pred Teboj.",
                ["mk"] = "Славен си Ти, Аллах, и благодарност Тебе. Сведочам дека нема божество освен Тебе; барам прошка и се каам пред Тебе.",
                ["sq"] = "Lavdi Ty, o Allah, dhe falënderim Ty. Dëshmoj se nuk ka hyjni përveç Teje; kërkoj falje dhe pendohem para Teje.",
                ["ur"] = "اے اللہ، تیری تعریف اور حمد ہے۔ میں گواہی دیتا ہوں کہ تیرے سوا کوئی معبود نہیں؛ میں تجھ سے بخشش مانگتا ہوں اور تیری طرف رجوع کرتا ہوں۔",
            },
        };
}
