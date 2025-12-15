using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace App
{
    // Весь конфиг DLC
    public class DlcConfig
    {
        [JsonPropertyName("version")]
        public string Version { get; set; } = "1.0";
        
        [JsonPropertyName("last_updated")]
        public string LastUpdated { get; set; } = "";
        
        [JsonPropertyName("dlc_list")]
        public List<DlcItem> DlcList { get; set; } = new(); 
    }
}