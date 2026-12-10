namespace TranSnowCasement.Models
{
    public class SettingOption
    {
        public SettingOption(string key, string displayName)
        {
            Key = key;
            DisplayName = displayName;
        }

        public string Key { get; }

        public string DisplayName { get; }
    }
}
