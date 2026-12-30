using Jotunn.Managers;

namespace NorthAdventures
{
    internal static class Translations
    {
        internal static void Register()
        {
            var localization = LocalizationManager.Instance.GetLocalization();
            void Add(string key, string english, string russian)
            {
                localization.AddTranslation("English", key, english);
                localization.AddTranslation("Russian", key, russian);
            }

            Add("$na_lantern", "Boss lantern", "Фонарь боссов");
            Add("$na_lantern_desc", "Its light always points to the altar of the next boss.", "Его свет всегда указывает на алтарь следующего босса.");
            Add("$na_hide", "Eikthyr hide", "Шкура Эйктюра");
            Add("$na_hide_desc", "A thick winter pelt. Static prickles under your fingers.", "Густой зимний мех. От прикосновения к нему по пальцам пробегают искры.");
            Add("$na_cape", "Eikthyr cape", "Плащ Эйктюра");
            Add("$na_cape_desc", "The great stag’s hide keeps the mountain cold at bay.", "Шкура великого оленя защищает от горного холода.");
            Add("$na_sled", "Sled", "Сани");
            Add("$na_sled_desc", "Carries baggage. Pull it uphill and ride it down.", "Сани для перевозки грузов.");
            Add("$na_sit", "Sit", "Сесть");
            Add("$na_stove", "Sled stove", "Печь для саней");
            Add("$na_stove_desc", "Fit to a sled. Burns wood in any weather. Roast food in the upper opening.", "Устанавливается на сани. Удобная печь, и согреет и еду приготовит.");
            Add("$na_bunk", "Sled sleeping shelf", "Спальная полка для саней");
            Add("$na_bunk_desc", "Fit to a sled. Sleep on hides and respawn beside the sled.", "Устанавливается на сани. Спите на шкурах и возрождайтесь рядом с санями.");
            Add("$na_bench", "Sled workbench", "Верстак для саней");
            Add("$na_bench_desc", "Fit to the rear rail of a sled. Craft and repair without a roof.", "Крепится к заднему борту саней.");
            Add("$na_pot", "Sled cauldron", "Котёл для саней");
            Add("$na_pot_desc", "Fit to a sled stove to cook cauldron recipes.", "Устанавливается на печь в санях. Позволяет готовить блюда по рецептам для котла.");
            Add("$na_mead", "Sled mead ketill", "Медоварня для саней");
            Add("$na_mead_desc", "Fit to a sled stove. Includes a small fermenter.", "Устанавливается на печь в санях. В комплект входит небольшая бродильная бочка.");
            Add("$na_release", "Let go", "Отпустить");
            Add("$na_pull", "Pull", "Тянуть");
            Add("$na_dismantle", "Dismantle", "Разобрать");
            Add("$na_shelf", "Sleeping shelf", "Спальная полка");
            Add("$na_fermenter", "Fermenter", "Бродильная бочка");
            Add("$na_take_food", "Take food", "Забрать еду");
            Add("$na_cook", "Cook", "Готовить");
            Add("$na_abbys", "Abbys", "Аббис");
            Add("$na_crystal", "Ice crystal", "Ледяной кристалл");
            Add("$na_seal", "Ice seal", "Ледяная печать");
            Add("$na_plunge", "Plunge Dyrnwyn into the ice", "Вонзить Дирнвин");
            Add("$na_need_dyrnwyn", "You'll need some strong weapon to destroy this seal", "Потребуется очень мощное оружие, что бы расколоть эту печать");
        }
    }
}
