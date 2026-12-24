namespace UniversalRPG.RgssVm;

/// <summary>
/// The "RPG" module that RPG Maker XP's own library provides before a game's scripts run:
/// the database classes (what Marshal.load of Data/*.rxdata instantiates), RPG::Cache,
/// RPG::Sprite and RPG::Weather. Written from the documented attributes; battle animation
/// playback and weather particles are not drawn (the classes exist and accept the calls).
/// </summary>
internal static class RgssRpgModule
{
    public const string Xp = """

module RPG
  class Map
    def initialize(width, height)
      @tileset_id = 1; @width = width; @height = height; @autoplay_bgm = false
      @bgm = RPG::AudioFile.new; @autoplay_bgs = false; @bgs = RPG::AudioFile.new("", 80)
      @encounter_list = []; @encounter_step = 30; @data = Table.new(width, height, 3); @events = {}
    end
    attr_accessor :tileset_id, :width, :height, :autoplay_bgm, :bgm, :autoplay_bgs, :bgs, :encounter_list, :encounter_step, :data, :events
  end
  class MapInfo
    def initialize; @name = ""; @parent_id = 0; @order = 0; @expanded = false; @scroll_x = 0; @scroll_y = 0; end
    attr_accessor :name, :parent_id, :order, :expanded, :scroll_x, :scroll_y
  end
  class Event
    def initialize(x, y); @id = 0; @name = ""; @x = x; @y = y; @pages = [RPG::Event::Page.new]; end
    attr_accessor :id, :name, :x, :y, :pages
    class Page
      def initialize
        @condition = RPG::Event::Page::Condition.new; @graphic = RPG::Event::Page::Graphic.new
        @move_type = 0; @move_speed = 3; @move_frequency = 3; @move_route = RPG::MoveRoute.new
        @walk_anime = true; @step_anime = false; @direction_fix = false; @through = false
        @always_on_top = false; @trigger = 0; @list = [RPG::EventCommand.new]
      end
      attr_accessor :condition, :graphic, :move_type, :move_speed, :move_frequency, :move_route, :walk_anime, :step_anime, :direction_fix, :through, :always_on_top, :trigger, :list
      class Condition
        def initialize
          @switch1_valid = false; @switch2_valid = false; @variable_valid = false; @self_switch_valid = false
          @switch1_id = 1; @switch2_id = 1; @variable_id = 1; @variable_value = 0; @self_switch_ch = "A"
        end
        attr_accessor :switch1_valid, :switch2_valid, :variable_valid, :self_switch_valid, :switch1_id, :switch2_id, :variable_id, :variable_value, :self_switch_ch
      end
      class Graphic
        def initialize; @tile_id = 0; @character_name = ""; @character_hue = 0; @direction = 2; @pattern = 0; @opacity = 255; @blend_type = 0; end
        attr_accessor :tile_id, :character_name, :character_hue, :direction, :pattern, :opacity, :blend_type
      end
    end
  end
  class EventCommand
    def initialize(code = 0, indent = 0, parameters = []); @code = code; @indent = indent; @parameters = parameters; end
    attr_accessor :code, :indent, :parameters
  end
  class MoveRoute
    def initialize; @repeat = true; @skippable = false; @list = [RPG::MoveCommand.new]; end
    attr_accessor :repeat, :skippable, :list
  end
  class MoveCommand
    def initialize(code = 0, parameters = []); @code = code; @parameters = parameters; end
    attr_accessor :code, :parameters
  end
  class AudioFile
    def initialize(name = "", volume = 100, pitch = 100); @name = name; @volume = volume; @pitch = pitch; end
    attr_accessor :name, :volume, :pitch
  end
  class Actor
    def initialize
      @id = 0; @name = ""; @class_id = 1; @initial_level = 1; @final_level = 99; @exp_basis = 30; @exp_inflation = 30
      @character_name = ""; @character_hue = 0; @battler_name = ""; @battler_hue = 0
      @parameters = Table.new(6, 100)
      (1..99).each do |i|
        @parameters[0, i] = 500 + i * 50; @parameters[1, i] = 500 + i * 50
        @parameters[2, i] = 50 + i * 5; @parameters[3, i] = 50 + i * 5; @parameters[4, i] = 50 + i * 5; @parameters[5, i] = 50 + i * 5
      end
      @weapon_id = 0; @armor1_id = 0; @armor2_id = 0; @armor3_id = 0; @armor4_id = 0
      @weapon_fix = false; @armor1_fix = false; @armor2_fix = false; @armor3_fix = false; @armor4_fix = false
    end
    attr_accessor :id, :name, :class_id, :initial_level, :final_level, :exp_basis, :exp_inflation, :character_name, :character_hue, :battler_name, :battler_hue, :parameters, :weapon_id, :armor1_id, :armor2_id, :armor3_id, :armor4_id, :weapon_fix, :armor1_fix, :armor2_fix, :armor3_fix, :armor4_fix
  end
  class Class
    def initialize
      @id = 0; @name = ""; @position = 0; @weapon_set = []; @armor_set = []
      @element_ranks = Table.new(1); @state_ranks = Table.new(1); @learnings = []
    end
    attr_accessor :id, :name, :position, :weapon_set, :armor_set, :element_ranks, :state_ranks, :learnings
    class Learning
      def initialize; @level = 1; @skill_id = 1; end
      attr_accessor :level, :skill_id
    end
  end
  class Skill
    def initialize
      @id = 0; @name = ""; @icon_name = ""; @description = ""; @scope = 0; @occasion = 1
      @animation1_id = 0; @animation2_id = 0; @menu_se = RPG::AudioFile.new("", 80); @common_event_id = 0
      @sp_cost = 0; @power = 0; @atk_f = 0; @eva_f = 0; @str_f = 0; @dex_f = 0; @agi_f = 0; @int_f = 100
      @hit = 100; @pdef_f = 0; @mdef_f = 100; @variance = 15; @element_set = []; @plus_state_set = []; @minus_state_set = []
    end
    attr_accessor :id, :name, :icon_name, :description, :scope, :occasion, :animation1_id, :animation2_id, :menu_se, :common_event_id, :sp_cost, :power, :atk_f, :eva_f, :str_f, :dex_f, :agi_f, :int_f, :hit, :pdef_f, :mdef_f, :variance, :element_set, :plus_state_set, :minus_state_set
  end
  class Item
    def initialize
      @id = 0; @name = ""; @icon_name = ""; @description = ""; @scope = 0; @occasion = 0
      @animation1_id = 0; @animation2_id = 0; @menu_se = RPG::AudioFile.new("", 80); @common_event_id = 0
      @price = 0; @consumable = true; @parameter_type = 0; @parameter_points = 0; @recover_hp_rate = 0; @recover_hp = 0
      @recover_sp_rate = 0; @recover_sp = 0; @hit = 100; @pdef_f = 0; @mdef_f = 0; @variance = 0
      @element_set = []; @plus_state_set = []; @minus_state_set = []
    end
    attr_accessor :id, :name, :icon_name, :description, :scope, :occasion, :animation1_id, :animation2_id, :menu_se, :common_event_id, :price, :consumable, :parameter_type, :parameter_points, :recover_hp_rate, :recover_hp, :recover_sp_rate, :recover_sp, :hit, :pdef_f, :mdef_f, :variance, :element_set, :plus_state_set, :minus_state_set
  end
  class Weapon
    def initialize
      @id = 0; @name = ""; @icon_name = ""; @description = ""; @animation1_id = 0; @animation2_id = 0
      @price = 0; @atk = 0; @pdef = 0; @mdef = 0; @str_plus = 0; @dex_plus = 0; @agi_plus = 0; @int_plus = 0
      @element_set = []; @plus_state_set = []; @minus_state_set = []
    end
    attr_accessor :id, :name, :icon_name, :description, :animation1_id, :animation2_id, :price, :atk, :pdef, :mdef, :str_plus, :dex_plus, :agi_plus, :int_plus, :element_set, :plus_state_set, :minus_state_set
  end
  class Armor
    def initialize
      @id = 0; @name = ""; @icon_name = ""; @description = ""; @kind = 0; @auto_state_id = 0; @price = 0
      @pdef = 0; @mdef = 0; @eva = 0; @str_plus = 0; @dex_plus = 0; @agi_plus = 0; @int_plus = 0
      @guard_element_set = []; @guard_state_set = []
    end
    attr_accessor :id, :name, :icon_name, :description, :kind, :auto_state_id, :price, :pdef, :mdef, :eva, :str_plus, :dex_plus, :agi_plus, :int_plus, :guard_element_set, :guard_state_set
  end
  class Enemy
    def initialize
      @id = 0; @name = ""; @battler_name = ""; @battler_hue = 0; @maxhp = 500; @maxsp = 500
      @str = 50; @dex = 50; @agi = 50; @int = 50; @atk = 100; @pdef = 100; @mdef = 100; @eva = 0
      @animation1_id = 0; @animation2_id = 0; @element_ranks = Table.new(1); @state_ranks = Table.new(1)
      @actions = [RPG::Enemy::Action.new]; @exp = 0; @gold = 0; @item_id = 0; @weapon_id = 0; @armor_id = 0; @treasure_prob = 100
    end
    attr_accessor :id, :name, :battler_name, :battler_hue, :maxhp, :maxsp, :str, :dex, :agi, :int, :atk, :pdef, :mdef, :eva, :animation1_id, :animation2_id, :element_ranks, :state_ranks, :actions, :exp, :gold, :item_id, :weapon_id, :armor_id, :treasure_prob
    class Action
      def initialize
        @kind = 0; @basic = 0; @skill_id = 1; @condition_turn_a = 0; @condition_turn_b = 1; @condition_hp = 100
        @condition_level = 1; @condition_switch_id = 0; @rating = 5
      end
      attr_accessor :kind, :basic, :skill_id, :condition_turn_a, :condition_turn_b, :condition_hp, :condition_level, :condition_switch_id, :rating
    end
  end
  class Troop
    def initialize; @id = 0; @name = ""; @members = []; @pages = [RPG::BattleEventPage.new]; end
    attr_accessor :id, :name, :members, :pages
    class Member
      def initialize; @enemy_id = 1; @x = 0; @y = 0; @hidden = false; @immortal = false; end
      attr_accessor :enemy_id, :x, :y, :hidden, :immortal
    end
    class Page
      def initialize; @condition = RPG::Troop::Page::Condition.new; @span = 0; @list = [RPG::EventCommand.new]; end
      attr_accessor :condition, :span, :list
      class Condition
        def initialize
          @turn_valid = false; @enemy_valid = false; @actor_valid = false; @switch_valid = false
          @turn_a = 0; @turn_b = 0; @enemy_index = 0; @enemy_hp = 50; @actor_id = 1; @actor_hp = 50; @switch_id = 1
        end
        attr_accessor :turn_valid, :enemy_valid, :actor_valid, :switch_valid, :turn_a, :turn_b, :enemy_index, :enemy_hp, :actor_id, :actor_hp, :switch_id
      end
    end
  end
  BattleEventPage = Troop::Page
  class State
    def initialize
      @id = 0; @name = ""; @animation_id = 0; @restriction = 0; @nonresistance = false; @zero_hp = false
      @cant_get_exp = false; @cant_evade = false; @slip_damage = false; @rating = 5; @hit_rate = 100
      @maxhp_rate = 100; @maxsp_rate = 100; @str_rate = 100; @dex_rate = 100; @agi_rate = 100; @int_rate = 100
      @atk_rate = 100; @pdef_rate = 100; @mdef_rate = 100; @eva = 0; @battle_only = true
      @hold_turn = 0; @auto_release_prob = 0; @shock_release_prob = 0; @guard_element_set = []
      @plus_state_set = []; @minus_state_set = []
    end
    attr_accessor :id, :name, :animation_id, :restriction, :nonresistance, :zero_hp, :cant_get_exp, :cant_evade, :slip_damage, :rating, :hit_rate, :maxhp_rate, :maxsp_rate, :str_rate, :dex_rate, :agi_rate, :int_rate, :atk_rate, :pdef_rate, :mdef_rate, :eva, :battle_only, :hold_turn, :auto_release_prob, :shock_release_prob, :guard_element_set, :plus_state_set, :minus_state_set
  end
  class Animation
    def initialize
      @id = 0; @name = ""; @animation_name = ""; @animation_hue = 0; @position = 1; @frame_max = 1
      @frames = [RPG::Animation::Frame.new]; @timings = []
    end
    attr_accessor :id, :name, :animation_name, :animation_hue, :position, :frame_max, :frames, :timings
    class Frame
      def initialize; @cell_max = 0; @cell_data = Table.new(0, 0); end
      attr_accessor :cell_max, :cell_data
    end
    class Timing
      def initialize
        @frame = 0; @se = RPG::AudioFile.new("", 80); @flash_scope = 0; @flash_color = Color.new(255, 255, 255, 255)
        @flash_duration = 5; @condition = 0
      end
      attr_accessor :frame, :se, :flash_scope, :flash_color, :flash_duration, :condition
    end
  end
  class Tileset
    def initialize
      @id = 0; @name = ""; @tileset_name = ""; @autotile_names = [""] * 7; @panorama_name = ""; @panorama_hue = 0
      @fog_name = ""; @fog_hue = 0; @fog_opacity = 64; @fog_blend_type = 0; @fog_zoom = 200; @fog_sx = 0; @fog_sy = 0
      @battleback_name = ""; @passages = Table.new(384); @priorities = Table.new(384); @priorities[0] = 5
      @terrain_tags = Table.new(384)
    end
    attr_accessor :id, :name, :tileset_name, :autotile_names, :panorama_name, :panorama_hue, :fog_name, :fog_hue, :fog_opacity, :fog_blend_type, :fog_zoom, :fog_sx, :fog_sy, :battleback_name, :passages, :priorities, :terrain_tags
  end
  class CommonEvent
    def initialize; @id = 0; @name = ""; @trigger = 0; @switch_id = 1; @list = [RPG::EventCommand.new]; end
    attr_accessor :id, :name, :trigger, :switch_id, :list
  end
  class System
    def initialize
      @magic_number = 0; @party_members = [1]; @elements = [nil, ""]; @switches = [nil, ""]; @variables = [nil, ""]
      @windowskin_name = ""; @title_name = ""; @gameover_name = ""; @battle_transition = ""
      @title_bgm = RPG::AudioFile.new; @battle_bgm = RPG::AudioFile.new; @battle_end_me = RPG::AudioFile.new; @gameover_me = RPG::AudioFile.new
      @cursor_se = RPG::AudioFile.new("", 80); @decision_se = RPG::AudioFile.new("", 80); @cancel_se = RPG::AudioFile.new("", 80)
      @buzzer_se = RPG::AudioFile.new("", 80); @equip_se = RPG::AudioFile.new("", 80); @shop_se = RPG::AudioFile.new("", 80)
      @save_se = RPG::AudioFile.new("", 80); @load_se = RPG::AudioFile.new("", 80); @battle_start_se = RPG::AudioFile.new("", 80)
      @escape_se = RPG::AudioFile.new("", 80); @actor_collapse_se = RPG::AudioFile.new("", 80); @enemy_collapse_se = RPG::AudioFile.new("", 80)
      @words = RPG::System::Words.new; @test_battlers = []; @test_troop_id = 1; @start_map_id = 1; @start_x = 0; @start_y = 0
      @battleback_name = ""; @battler_name = ""; @battler_hue = 0; @edit_map_id = 1
    end
    attr_accessor :magic_number, :party_members, :elements, :switches, :variables, :windowskin_name, :title_name, :gameover_name, :battle_transition, :title_bgm, :battle_bgm, :battle_end_me, :gameover_me, :cursor_se, :decision_se, :cancel_se, :buzzer_se, :equip_se, :shop_se, :save_se, :load_se, :battle_start_se, :escape_se, :actor_collapse_se, :enemy_collapse_se, :words, :test_battlers, :test_troop_id, :start_map_id, :start_x, :start_y, :battleback_name, :battler_name, :battler_hue, :edit_map_id
    class Words
      def initialize
        @gold = ""; @hp = ""; @sp = ""; @str = ""; @dex = ""; @agi = ""; @int = ""; @atk = ""; @pdef = ""; @mdef = ""
        @weapon = ""; @armor1 = ""; @armor2 = ""; @armor3 = ""; @armor4 = ""; @attack = ""; @skill = ""; @guard = ""
        @item = ""; @equip = ""
      end
      attr_accessor :gold, :hp, :sp, :str, :dex, :agi, :int, :atk, :pdef, :mdef, :weapon, :armor1, :armor2, :armor3, :armor4, :attack, :skill, :guard, :item, :equip
    end
    class TestBattler
      def initialize; @actor_id = 1; @level = 1; @weapon_id = 0; @armor1_id = 0; @armor2_id = 0; @armor3_id = 0; @armor4_id = 0; end
      attr_accessor :actor_id, :level, :weapon_id, :armor1_id, :armor2_id, :armor3_id, :armor4_id
    end
  end
  module Cache
    @cache = {}
    def self.load_bitmap(folder_name, filename, hue = 0)
      path = folder_name + filename
      @cache = {} if @cache == nil
      if not @cache.include?(path) or @cache[path].disposed?
        if filename != ""
          @cache[path] = Bitmap.new(path)
        else
          @cache[path] = Bitmap.new(32, 32)
        end
      end
      if hue == 0
        @cache[path]
      else
        key = [path, hue]
        if not @cache.include?(key) or @cache[key].disposed?
          @cache[key] = @cache[path].clone
          @cache[key].hue_change(hue)
        end
        @cache[key]
      end
    end
    def self.animation(filename, hue); self.load_bitmap("Graphics/Animations/", filename, hue); end
    def self.autotile(filename); self.load_bitmap("Graphics/Autotiles/", filename); end
    def self.battleback(filename); self.load_bitmap("Graphics/Battlebacks/", filename); end
    def self.battler(filename, hue); self.load_bitmap("Graphics/Battlers/", filename, hue); end
    def self.character(filename, hue); self.load_bitmap("Graphics/Characters/", filename, hue); end
    def self.fog(filename, hue); self.load_bitmap("Graphics/Fogs/", filename, hue); end
    def self.gameover(filename); self.load_bitmap("Graphics/Gameovers/", filename); end
    def self.icon(filename); self.load_bitmap("Graphics/Icons/", filename); end
    def self.panorama(filename, hue); self.load_bitmap("Graphics/Panoramas/", filename, hue); end
    def self.picture(filename); self.load_bitmap("Graphics/Pictures/", filename); end
    def self.tileset(filename); self.load_bitmap("Graphics/Tilesets/", filename); end
    def self.title(filename); self.load_bitmap("Graphics/Titles/", filename); end
    def self.windowskin(filename); self.load_bitmap("Graphics/Windowskins/", filename); end
    def self.tile(filename, tile_id, hue)
      key = [filename, tile_id, hue]
      if not @cache.include?(key) or @cache[key].disposed?
        @cache[key] = Bitmap.new(32, 32)
        x = (tile_id - 384) % 8 * 32
        y = (tile_id - 384) / 8 * 32
        rect = Rect.new(x, y, 32, 32)
        @cache[key].blt(0, 0, self.tileset(filename), rect)
        @cache[key].hue_change(hue)
      end
      @cache[key]
    end
    def self.clear; @cache = {}; GC.start; end
  end
  class Sprite < ::Sprite
    @@_animations = []
    @@_reference_count = {}
    def initialize(viewport = nil)
      super(viewport)
      @_whiten_duration = 0; @_appear_duration = 0; @_escape_duration = 0; @_collapse_duration = 0
      @_damage_duration = 0; @_animation_duration = 0; @_blink = false
    end
    def dispose
      dispose_damage; dispose_animation; dispose_loop_animation
      super
    end
    def whiten
      self.blend_type = 0; self.color.set(255, 255, 255, 128); self.opacity = 255
      @_whiten_duration = 16; @_appear_duration = 0; @_escape_duration = 0; @_collapse_duration = 0
    end
    def appear
      self.blend_type = 0; self.color.set(0, 0, 0, 0); self.opacity = 0
      @_appear_duration = 16; @_whiten_duration = 0; @_escape_duration = 0; @_collapse_duration = 0
    end
    def escape
      self.blend_type = 0; self.color.set(0, 0, 0, 0)
      @_escape_duration = 32; @_whiten_duration = 0; @_appear_duration = 0; @_collapse_duration = 0
    end
    def collapse
      self.blend_type = 1; self.color.set(255, 64, 64, 255)
      @_collapse_duration = 48; @_whiten_duration = 0; @_appear_duration = 0; @_escape_duration = 0
    end
    def damage(value, critical)
      dispose_damage
      @_damage_duration = 40
    end
    def animation(animation, hit); @_animation = animation; @_animation_duration = 0; end
    def loop_animation(animation); @_loop_animation = animation; end
    def dispose_damage; @_damage_sprite = nil; end
    def dispose_animation; @_animation = nil; end
    def dispose_loop_animation; @_loop_animation = nil; end
    def blink_on; @_blink = true; end
    def blink_off; @_blink = false; end
    def blink?; @_blink; end
    def effect?
      @_whiten_duration > 0 or @_appear_duration > 0 or @_escape_duration > 0 or @_collapse_duration > 0 or @_damage_duration > 0 or @_animation_duration > 0
    end
    def update
      super
      if @_whiten_duration > 0
        @_whiten_duration -= 1
        self.color.alpha = 128 - (16 - @_whiten_duration) * 10
      end
      if @_appear_duration > 0
        @_appear_duration -= 1
        self.opacity = (16 - @_appear_duration) * 16
      end
      if @_escape_duration > 0
        @_escape_duration -= 1
        self.opacity = 256 - (32 - @_escape_duration) * 10
      end
      if @_collapse_duration > 0
        @_collapse_duration -= 1
        self.opacity = 256 - (48 - @_collapse_duration) * 6
      end
      @_damage_duration -= 1 if @_damage_duration > 0
      @_animation_duration -= 1 if @_animation_duration > 0
      if @_blink
        @_blink_count = (@_blink_count || 0) + 1
        @_blink_count %= 32
        alpha = @_blink_count < 16 ? (16 - @_blink_count) * 6 : (@_blink_count - 16) * 6
        self.color.set(255, 255, 255, alpha)
      end
    end
    def flash(color, duration); super; end
  end
  class Weather
    attr_reader :type, :max, :ox, :oy
    def initialize(viewport = nil); @type = 0; @max = 0; @ox = 0; @oy = 0; end
    def dispose; end
    def type=(type); @type = type; end
    def max=(max); @max = max; end
    def ox=(ox); @ox = ox; end
    def oy=(oy); @oy = oy; end
    def update; end
  end
end

""";
}
