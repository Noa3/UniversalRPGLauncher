namespace UniversalRPG.Plugins;

/// <summary>The Ruby side of <c>Input</c>; all state lives in <c>RgssInputState</c> on the host.</summary>
internal static class RgssInputRubySource
{
    public const string Source = """
        module Input
          DOWN = 2; LEFT = 4; RIGHT = 6; UP = 8
          A = 11; B = 12; C = 13; X = 14; Y = 15; Z = 16; L = 17; R = 18
          SHIFT = 21; CTRL = 22; ALT = 23
          F5 = 25; F6 = 26; F7 = 27; F8 = 28; F9 = 29
          def self.update; rgss_input(:update, 0); nil; end
          def self.trigger?(k); rgss_input(:trigger, k); end
          def self.press?(k); rgss_input(:press, k); end
          def self.repeat?(k); rgss_input(:repeat, k); end
          def self.release?(k); rgss_input(:release, k); end
          def self.dir4; rgss_input(:dir4, 0); end
          def self.dir8; rgss_input(:dir8, 0); end
        end
        """;
}
