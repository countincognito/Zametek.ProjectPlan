using Shouldly;
using System.Linq;
using Xunit;
using Zametek.Common.ProjectPlan;

namespace Zametek.Data.ProjectPlan.Tests
{
    /// <summary>
    /// Tests for the version mapping of the app settings around the v0.6.1
    /// introduction of the recently opened project file list. v0.6.0 stays
    /// frozen without the recents members, so upgrading defaults them (the
    /// default cap and an empty list) and downgrading drops them.
    /// </summary>
    public class AppSettingsMapperTests
    {
        [Fact]
        public void VersionMapper_Given_v0_6_0_AppSettings_When_UpgradedTo_v0_6_1_Then_RecentsDefault()
        {
            var mapper = new VersionMapper();

            var settings_v0_6_0 = new v0_6_0.AppSettingsModel
            {
                ProjectDirectory = @"C:\projects",
                DefaultShowDates = true,
                DefaultUseClassicDates = true,
                DefaultNonWorkingDayMode = NonWorkingDayMode.Weekends,
                DefaultHideCost = true,
                DefaultHideBilling = true,
                SelectedTheme = @"Dark",
            };

            v0_6_1.AppSettingsModel settings_v0_6_1 = v0_6_1.Converter.Upgrade(mapper, settings_v0_6_0);

            settings_v0_6_1.Version.ShouldBe(Versions.v0_6_1);
            settings_v0_6_1.ProjectDirectory.ShouldBe(@"C:\projects");
            settings_v0_6_1.DefaultShowDates.ShouldBeTrue();
            settings_v0_6_1.DefaultUseClassicDates.ShouldBeTrue();
            settings_v0_6_1.DefaultNonWorkingDayMode.ShouldBe(NonWorkingDayMode.Weekends);
            settings_v0_6_1.DefaultHideCost.ShouldBeTrue();
            settings_v0_6_1.DefaultHideBilling.ShouldBeTrue();
            settings_v0_6_1.SelectedTheme.ShouldBe(@"Dark");
            settings_v0_6_1.MaxRecentProjectFilePaths.ShouldBe(10);
            settings_v0_6_1.RecentProjectFilePaths.ShouldBeEmpty();
        }

        [Fact]
        public void VersionMapper_Given_CurrentAppSettings_When_RoundTrippedThrough_v0_6_0_Then_RecentsReset()
        {
            var mapper = new VersionMapper();

            var current = new AppSettingsModel
            {
                ProjectDirectory = @"C:\projects",
                SelectedTheme = @"Dark",
                MaxRecentProjectFilePaths = 5,
                RecentProjectFilePaths = [@"C:\projects\alpha.zpp", @"C:\projects\beta.zpp"],
            };

            v0_6_0.AppSettingsModel downgraded = mapper.FromCurrentToV0_6_0(current);
            AppSettingsModel roundTripped = Converter.Upgrade(downgraded);

            roundTripped.ProjectDirectory.ShouldBe(@"C:\projects");
            roundTripped.SelectedTheme.ShouldBe(@"Dark");

            // The recents members have no v0.6.0 representation, so they reset.
            roundTripped.MaxRecentProjectFilePaths.ShouldBe(10);
            roundTripped.RecentProjectFilePaths.ShouldBeEmpty();
        }

        [Fact]
        public void VersionMapper_Given_CurrentAppSettings_When_RoundTrippedThrough_v0_6_1_Then_AllMembersSurvive()
        {
            var mapper = new VersionMapper();

            var current = new AppSettingsModel
            {
                Version = Versions.v0_6_1,
                ProjectDirectory = @"C:\projects",
                DefaultShowDates = true,
                DefaultUseClassicDates = true,
                DefaultNonWorkingDayMode = NonWorkingDayMode.CustomCalendar,
                DefaultHideCost = true,
                DefaultHideBilling = true,
                SelectedTheme = @"Dark",
                MaxRecentProjectFilePaths = 5,
                RecentProjectFilePaths = [@"C:\projects\alpha.zpp", @"C:\projects\beta.zpp"],
            };

            AppSettingsModel roundTripped = mapper.FromV0_6_1ToCurrent(mapper.FromCurrentToV0_6_1(current));

            roundTripped.ShouldBeEquivalentTo(current);
        }

        // The setting of the recovery copies came after v0.6.1 was released, as a member with a default. The copies are
        // on by default, and so a test of the member must turn them off.
        [Fact]
        public void VersionMapper_Given_RecoveryCopiesOff_When_RoundTrippedThrough_v0_6_1_Then_TheyStayOff()
        {
            var mapper = new VersionMapper();
            var current = new AppSettingsModel { Version = Versions.v0_6_1, KeepRecoveryCopy = false };

            mapper.FromV0_6_1ToCurrent(mapper.FromCurrentToV0_6_1(current)).KeepRecoveryCopy.ShouldBeFalse();
        }

        [Fact]
        public void VersionMapper_Given_ASettingsFileFromBeforeTheRecoveryCopies_Then_TheyAreOn()
        {
            var mapper = new VersionMapper();
            v0_6_1.AppSettingsModel stored = Newtonsoft.Json.JsonConvert.DeserializeObject<v0_6_1.AppSettingsModel>(@"{ ""SelectedTheme"": ""Dark"" }")!;

            stored.KeepRecoveryCopy.ShouldBeTrue();
            mapper.FromV0_6_1ToCurrent(stored).KeepRecoveryCopy.ShouldBeTrue();
            mapper.FromV0_6_0ToCurrent(new v0_6_0.AppSettingsModel()).KeepRecoveryCopy.ShouldBeTrue();
        }

        // The place of the main window came after v0.6.1 was released, as a member that can be null. Null means that
        // nothing is saved.
        [Fact]
        public void VersionMapper_Given_AMainWindowPlacement_When_RoundTrippedThrough_v0_6_1_Then_ItStays()
        {
            var mapper = new VersionMapper();
            var placement = new WindowPlacementModel { X = -1500, Y = 100, Width = 1280.5, Height = 800.25, IsMaximized = true };
            var current = new AppSettingsModel { Version = Versions.v0_6_1, MainWindowPlacement = placement };

            v0_6_1.AppSettingsModel stored = mapper.FromCurrentToV0_6_1(current);

            stored.MainWindowPlacement.ShouldBe(new v0_6_1.WindowPlacementModel { X = -1500, Y = 100, Width = 1280.5, Height = 800.25, IsMaximized = true });
            mapper.FromV0_6_1ToCurrent(stored).MainWindowPlacement.ShouldBe(placement);
        }

        [Fact]
        public void VersionMapper_Given_NoMainWindowPlacement_When_RoundTrippedThrough_v0_6_1_Then_ItStaysNull()
        {
            var mapper = new VersionMapper();
            var current = new AppSettingsModel { Version = Versions.v0_6_1 };

            v0_6_1.AppSettingsModel stored = mapper.FromCurrentToV0_6_1(current);

            stored.MainWindowPlacement.ShouldBeNull();
            mapper.FromV0_6_1ToCurrent(stored).MainWindowPlacement.ShouldBeNull();
        }

        [Fact]
        public void VersionMapper_Given_ASettingsFileFromBeforeTheMainWindowPlacement_Then_NothingIsSaved()
        {
            var mapper = new VersionMapper();
            v0_6_1.AppSettingsModel stored = Newtonsoft.Json.JsonConvert.DeserializeObject<v0_6_1.AppSettingsModel>(@"{ ""SelectedTheme"": ""Dark"", ""KeepRecoveryCopy"": false }")!;

            stored.MainWindowPlacement.ShouldBeNull();
            mapper.FromV0_6_1ToCurrent(stored).MainWindowPlacement.ShouldBeNull();
            mapper.FromV0_6_0ToCurrent(new v0_6_0.AppSettingsModel()).MainWindowPlacement.ShouldBeNull();
        }

        // The JSON that the desktop writes (the serializer settings of its SettingService): the value is an object with five
        // members, and a null value writes nothing, as in a file from before the setting.
        [Fact]
        public void Json_Given_TheSettingsOfTheDesktop_Then_TheMainWindowPlacementIsAnObjectOrNothing()
        {
            var settings = new Newtonsoft.Json.JsonSerializerSettings
            {
                Formatting = Newtonsoft.Json.Formatting.Indented,
                NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore,
            };
            var withPlacement = new v0_6_1.AppSettingsModel
            {
                MainWindowPlacement = new v0_6_1.WindowPlacementModel { X = 312, Y = 140, Width = 1280, Height = 800, IsMaximized = true },
            };

            Newtonsoft.Json.Linq.JObject json = Newtonsoft.Json.Linq.JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(withPlacement, settings));
            string withoutPlacement = Newtonsoft.Json.JsonConvert.SerializeObject(new v0_6_1.AppSettingsModel(), settings);

            var placement = (Newtonsoft.Json.Linq.JObject)json[@"MainWindowPlacement"]!;
            placement.Properties().Select(x => x.Name).ShouldBe([@"X", @"Y", @"Width", @"Height", @"IsMaximized"]);
            ((double)placement[@"X"]!).ShouldBe(312.0);
            ((double)placement[@"Height"]!).ShouldBe(800.0);
            ((bool)placement[@"IsMaximized"]!).ShouldBeTrue();
            withoutPlacement.ShouldNotContain(@"MainWindowPlacement");
            Newtonsoft.Json.JsonConvert.DeserializeObject<v0_6_1.AppSettingsModel>(json.ToString())!.MainWindowPlacement.ShouldBe(withPlacement.MainWindowPlacement);
        }
    }
}
