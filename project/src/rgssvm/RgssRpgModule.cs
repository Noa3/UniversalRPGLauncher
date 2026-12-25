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

    /// <summary>
    /// The "RPG" module of RPG Maker VX and VX Ace (one set of classes for both: the attributes
    /// are a superset, and Marshal.load only fills in what the game's own data holds).
    /// </summary>
    public const string VxAce = """

module RPG
  class Map
    def initialize(width, height)
      @display_name = ""; @tileset_id = 1; @width = width; @height = height; @scroll_type = 0
      @specify_battleback = false; @battleback_floor_name = ""; @battleback_wall_name = ""
      @autoplay_bgm = false; @bgm = RPG::BGM.new; @autoplay_bgs = false; @bgs = RPG::BGS.new("", 80)
      @disable_dashing = false; @encounter_list = []; @encounter_step = 30; @parallax_name = ""
      @parallax_loop_x = false; @parallax_loop_y = false; @parallax_sx = 0; @parallax_sy = 0; @parallax_show = false
      @note = ""; @data = Table.new(width, height, 4); @events = {}
    end
    attr_accessor :display_name, :tileset_id, :width, :height, :scroll_type, :specify_battleback, :battleback1_name, :battleback2_name, :battleback_floor_name, :battleback_wall_name, :autoplay_bgm, :bgm, :autoplay_bgs, :bgs, :disable_dashing, :encounter_list, :encounter_step, :parallax_name, :parallax_loop_x, :parallax_loop_y, :parallax_sx, :parallax_sy, :parallax_show, :note, :data, :events
    class Encounter
      def initialize; @troop_id = 1; @weight = 10; @region_set = []; end
      attr_accessor :troop_id, :weight, :region_set
    end
  end
  class MapInfo
    def initialize; @name = ""; @parent_id = 0; @order = 0; @expanded = false; @scroll_x = 0; @scroll_y = 0; end
    attr_accessor :name, :parent_id, :order, :expanded, :scroll_x, :scroll_y
  end
  class Area
    def initialize; @id = 0; @name = ""; @map_id = 0; @rect = Rect.new(0, 0, 0, 0); @encounter_list = []; @order = 0; end
    attr_accessor :id, :name, :map_id, :rect, :encounter_list, :order
  end
  class Event
    def initialize(x, y); @id = 0; @name = ""; @x = x; @y = y; @pages = [RPG::Event::Page.new]; end
    attr_accessor :id, :name, :x, :y, :pages
    class Page
      def initialize
        @condition = RPG::Event::Page::Condition.new; @graphic = RPG::Event::Page::Graphic.new
        @move_type = 0; @move_speed = 3; @move_frequency = 3; @move_route = RPG::MoveRoute.new
        @walk_anime = true; @step_anime = false; @direction_fix = false; @through = false
        @priority_type = 0; @trigger = 0; @list = [RPG::EventCommand.new]
      end
      attr_accessor :condition, :graphic, :move_type, :move_speed, :move_frequency, :move_route, :walk_anime, :step_anime, :direction_fix, :through, :priority_type, :trigger, :list
      class Condition
        def initialize
          @switch1_valid = false; @switch2_valid = false; @variable_valid = false; @self_switch_valid = false
          @item_valid = false; @actor_valid = false
          @switch1_id = 1; @switch2_id = 1; @variable_id = 1; @variable_value = 0; @self_switch_ch = "A"
          @item_id = 1; @actor_id = 1
        end
        attr_accessor :switch1_valid, :switch2_valid, :variable_valid, :self_switch_valid, :item_valid, :actor_valid, :switch1_id, :switch2_id, :variable_id, :variable_value, :self_switch_ch, :item_id, :actor_id
      end
      class Graphic
        def initialize; @tile_id = 0; @character_name = ""; @character_index = 0; @direction = 2; @pattern = 0; end
        attr_accessor :tile_id, :character_name, :character_index, :direction, :pattern
      end
    end
  end
  class EventCommand
    def initialize(code = 0, indent = 0, parameters = []); @code = code; @indent = indent; @parameters = parameters; end
    attr_accessor :code, :indent, :parameters
  end
  class MoveRoute
    def initialize; @repeat = true; @skippable = false; @wait = false; @list = [RPG::MoveCommand.new]; end
    attr_accessor :repeat, :skippable, :wait, :list
  end
  class MoveCommand
    def initialize(code = 0, parameters = []); @code = code; @parameters = parameters; end
    attr_accessor :code, :parameters
  end
  class BaseItem
    def initialize
      @id = 0; @name = ""; @icon_index = 0; @description = ""; @features = []; @note = ""
    end
    attr_accessor :id, :name, :icon_index, :description, :features, :note
    class Feature
      def initialize(code = 0, data_id = 0, value = 0); @code = code; @data_id = data_id; @value = value; end
      attr_accessor :code, :data_id, :value
    end
  end
  class UsableItem < BaseItem
    def initialize
      super
      @scope = 0; @occasion = 0; @speed = 0; @animation_id = 0; @success_rate = 100; @repeats = 1
      @tp_gain = 0; @hit_type = 0; @damage = RPG::UsableItem::Damage.new; @effects = []
      @base_damage = 0; @variance = 20; @atk_f = 0; @spi_f = 0; @physical_attack = false; @damage_to_mp = false
      @absorb_damage = false; @ignore_defense = false; @element_set = []; @plus_state_set = []; @minus_state_set = []
      @animation_id = 0; @common_event_id = 0; @menu_se = RPG::SE.new("Decision2", 80)
    end
    attr_accessor :scope, :occasion, :speed, :animation_id, :success_rate, :repeats, :tp_gain, :hit_type, :damage, :effects,
      :base_damage, :variance, :atk_f, :spi_f, :physical_attack, :damage_to_mp, :absorb_damage, :ignore_defense,
      :element_set, :plus_state_set, :minus_state_set, :common_event_id, :menu_se, :hit, :mdef_f, :def_f
    def for_opponent?; [1, 2, 3, 4, 5, 6].include?(@scope); end
    def for_friend?; [7, 8, 9, 10, 11].include?(@scope); end
    def for_dead_friend?; [9, 10].include?(@scope); end
    def for_user?; @scope == 11; end
    def for_one?; [1, 3, 4, 5, 6, 7, 9, 11].include?(@scope); end
    def for_one_friend?; [7, 9, 11].include?(@scope); end
    def for_two?; @scope == 5; end
    def for_three?; @scope == 6; end
    def for_random?; (RGSS_VERSION == "3.0.1" ? [3, 4, 5, 6] : [4, 5, 6]).include?(@scope); end
    def for_all?; [2, 8, 10].include?(@scope); end
    def dual?; @scope == 3; end
    def need_selection?; [1, 3, 7, 9].include?(@scope); end
    def battle_ok?; [0, 1].include?(@occasion); end
    def menu_ok?; [0, 2].include?(@occasion); end
    def certain?; @hit_type == 0; end
    def physical?; @hit_type == 1; end
    def magical?; @hit_type == 2; end
    def number_of_targets; for_random? ? (RGSS_VERSION == "3.0.1" ? @scope - 2 : @scope - 3) : 1; end
    class Damage
      def initialize; @type = 0; @element_id = 0; @formula = "0"; @variance = 20; @critical = false; end
      attr_accessor :type, :element_id, :formula, :variance, :critical
    end
    class Effect
      def initialize(code = 0, data_id = 0, value1 = 0, value2 = 0); @code = code; @data_id = data_id; @value1 = value1; @value2 = value2; end
      attr_accessor :code, :data_id, :value1, :value2
    end
  end
  class Skill < UsableItem
    def initialize
      super
      @scope = 1; @stype_id = 1; @mp_cost = 0; @tp_cost = 0; @message1 = ""; @message2 = ""; @required_wtype_id1 = 0; @required_wtype_id2 = 0
    end
    attr_accessor :stype_id, :mp_cost, :tp_cost, :message1, :message2, :required_wtype_id1, :required_wtype_id2
  end
  class Item < UsableItem
    def initialize
      super
      @scope = 7; @itype_id = 1; @price = 0; @consumable = true
      @recover_hp_rate = 0; @recover_hp = 0; @recover_mp_rate = 0; @recover_mp = 0; @parameter_type = 0; @parameter_points = 0
    end
    attr_accessor :itype_id, :price, :consumable, :recover_hp_rate, :recover_hp, :recover_mp_rate, :recover_mp, :parameter_type, :parameter_points
  end
  class EquipItem < BaseItem
    def initialize; super; @price = 0; @etype_id = 0; @params = [0] * 8; @atk = 0; @def = 0; @spi = 0; @agi = 0; @two_handed = false; @fast_attack = false; @dual_attack = false; @critical_bonus = false; @element_set = []; @state_set = []; @prevent_critical = false; @half_mp_cost = false; @double_exp_gain = false; @auto_hp_recover = false; @kind = 0; @eva = 0; end
    attr_accessor :price, :etype_id, :params, :atk, :def, :spi, :agi, :two_handed, :fast_attack, :dual_attack, :critical_bonus, :element_set, :state_set, :prevent_critical, :half_mp_cost, :double_exp_gain, :auto_hp_recover, :kind, :eva
    def performance; (@params || [0]).inject(0) { |a, b| a + b } + (@features ? @features.size : 0); end
  end
  class Weapon < EquipItem
    def initialize; super; @wtype_id = 0; @animation_id = 0; @hit = 95; @atk = 0; end
    attr_accessor :wtype_id, :animation_id, :hit
  end
  class Armor < EquipItem
    def initialize; super; @atype_id = 0; @etype_id = 1; @eva = 0; end
    attr_accessor :atype_id
  end
  class Actor < BaseItem
    def initialize
      super
      @nickname = ""; @class_id = 1; @initial_level = 1; @max_level = 99; @character_name = ""; @character_index = 0
      @face_name = ""; @face_index = 0; @equips = [0, 0, 0, 0, 0]
      @weapon_id = 0; @armor1_id = 0; @armor2_id = 0; @armor3_id = 0; @armor4_id = 0; @exp_basis = 25; @exp_inflation = 35
      @parameters = Table.new(6, 100); @fix_equipment = false; @auto_battle = false; @critical_bonus = false; @two_swords_style = false; @super_guard = false; @pharmacology = false
    end
    attr_accessor :nickname, :class_id, :initial_level, :max_level, :character_name, :character_index, :face_name, :face_index, :equips, :weapon_id, :armor1_id, :armor2_id, :armor3_id, :armor4_id, :exp_basis, :exp_inflation, :parameters, :fix_equipment, :auto_battle, :critical_bonus, :two_swords_style, :super_guard, :pharmacology
  end
  class Class < BaseItem
    def initialize
      super
      @exp_params = [30, 20, 30, 30]; @params = Table.new(8, 100); @learnings = []; @position = 0; @weapon_set = []; @armor_set = []
      @element_ranks = Table.new(1); @state_ranks = Table.new(1); @skill_name_valid = false; @skill_name = ""
    end
    attr_accessor :exp_params, :params, :learnings, :position, :weapon_set, :armor_set, :element_ranks, :state_ranks, :skill_name_valid, :skill_name
    def exp_for_level(level)
      lv = level.to_f; basis = @exp_params[0].to_f; extra = @exp_params[1].to_f
      acc_a = @exp_params[2].to_f; acc_b = @exp_params[3].to_f
      return (basis * ((lv - 1) ** (0.9 + acc_a / 250)) * lv * (lv + 1) / (6 + lv ** 2 / 50.0 / acc_b) + (lv - 1) * extra).round.to_i
    end
    class Learning
      def initialize; @level = 1; @skill_id = 1; @note = ""; end
      attr_accessor :level, :skill_id, :note
    end
  end
  class Enemy < BaseItem
    def initialize
      super
      @battler_name = ""; @battler_hue = 0; @params = [100, 0, 10, 10, 10, 10, 10, 10]; @exp = 0; @gold = 0
      @drop_items = [RPG::Enemy::DropItem.new, RPG::Enemy::DropItem.new, RPG::Enemy::DropItem.new]
      @actions = [RPG::Enemy::Action.new]
      @maxhp = 10; @maxmp = 10; @atk = 10; @def = 10; @spi = 10; @agi = 10; @hit = 95; @eva = 5
      @drop_item1 = RPG::Enemy::DropItem.new; @drop_item2 = RPG::Enemy::DropItem.new
      @levitate = false; @has_critical = false; @element_ranks = Table.new(1); @state_ranks = Table.new(1)
    end
    attr_accessor :battler_name, :battler_hue, :params, :exp, :gold, :drop_items, :actions, :maxhp, :maxmp, :atk, :def, :spi, :agi, :hit, :eva, :drop_item1, :drop_item2, :levitate, :has_critical, :element_ranks, :state_ranks
    class DropItem
      def initialize; @kind = 0; @data_id = 1; @denominator = 1; @item_id = 1; @weapon_id = 1; @armor_id = 1; end
      attr_accessor :kind, :data_id, :denominator, :item_id, :weapon_id, :armor_id
    end
    class Action
      def initialize; @condition_type = 0; @condition_param1 = 0; @condition_param2 = 0; @skill_id = 1; @rating = 5
        @kind = 0; @basic = 0; @condition_turn_a = 0; @condition_turn_b = 1; @condition_hp = 100; @condition_level = 1; @condition_switch_id = 0; end
      attr_accessor :condition_type, :condition_param1, :condition_param2, :skill_id, :rating, :kind, :basic, :condition_turn_a, :condition_turn_b, :condition_hp, :condition_level, :condition_switch_id
    end
  end
  class State < BaseItem
    def initialize
      super
      @restriction = 0; @priority = 50; @remove_at_battle_end = false; @remove_by_restriction = false
      @auto_removal_timing = 0; @min_turns = 1; @max_turns = 1; @remove_by_damage = false; @chance_by_damage = 100
      @remove_by_walking = false; @steps_to_remove = 100; @message1 = ""; @message2 = ""; @message3 = ""; @message4 = ""
      @icon_index = 0; @nonresistance = false; @offset_by_opposite = false; @hold_turn = 0; @auto_release_prob = 0
      @slip_damage = false; @reflect_slip = false; @battle_only = false; @release_by_damage = false; @atk_rate = 100
      @def_rate = 100; @spi_rate = 100; @agi_rate = 100; @hit_rate = 100; @eva_rate = 100; @cri_rate = 100; @odds = 100
      @element_set = []; @state_set = []; @plus_state_set = []; @minus_state_set = []; @animation_id = 0; @extension = 0; @special_flags = 0
    end
    attr_accessor :restriction, :priority, :remove_at_battle_end, :remove_by_restriction, :auto_removal_timing, :min_turns, :max_turns, :remove_by_damage, :chance_by_damage, :remove_by_walking, :steps_to_remove, :message1, :message2, :message3, :message4, :nonresistance, :offset_by_opposite, :hold_turn, :auto_release_prob, :slip_damage, :reflect_slip, :battle_only, :release_by_damage, :atk_rate, :def_rate, :spi_rate, :agi_rate, :hit_rate, :eva_rate, :cri_rate, :odds, :element_set, :state_set, :plus_state_set, :minus_state_set, :animation_id, :extension, :special_flags
  end
  class Troop
    def initialize; @id = 0; @name = ""; @members = []; @pages = [RPG::Troop::Page.new]; end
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
          @turn_ending = false; @turn_valid = false; @enemy_valid = false; @actor_valid = false; @switch_valid = false
          @turn_a = 0; @turn_b = 0; @enemy_index = 0; @enemy_hp = 50; @actor_id = 1; @actor_hp = 50; @switch_id = 1
        end
        attr_accessor :turn_ending, :turn_valid, :enemy_valid, :actor_valid, :switch_valid, :turn_a, :turn_b, :enemy_index, :enemy_hp, :actor_id, :actor_hp, :switch_id
      end
    end
  end
  class Animation
    def initialize
      @id = 0; @name = ""; @animation1_name = ""; @animation1_hue = 0; @animation2_name = ""; @animation2_hue = 0
      @position = 1; @frame_max = 1; @frames = [RPG::Animation::Frame.new]; @timings = []
      @animation_name = ""; @animation_hue = 0; @speed = 4
    end
    attr_accessor :id, :name, :animation1_name, :animation1_hue, :animation2_name, :animation2_hue, :position, :frame_max, :frames, :timings, :animation_name, :animation_hue, :speed
    class Frame
      def initialize; @cell_max = 0; @cell_data = Table.new(0, 0); end
      attr_accessor :cell_max, :cell_data
    end
    class Timing
      def initialize; @frame = 0; @se = RPG::SE.new("", 80); @flash_scope = 0; @flash_color = Color.new(255, 255, 255, 255); @flash_duration = 5; end
      attr_accessor :frame, :se, :flash_scope, :flash_color, :flash_duration
    end
  end
  class Tileset
    def initialize
      @id = 0; @mode = 1; @name = ""; @tileset_names = Array.new(9).collect { "" }
      @flags = Table.new(8192); @note = ""
    end
    attr_accessor :id, :mode, :name, :tileset_names, :flags, :note
  end
  class CommonEvent
    def initialize; @id = 0; @name = ""; @trigger = 0; @switch_id = 1; @list = [RPG::EventCommand.new]; end
    attr_accessor :id, :name, :trigger, :switch_id, :list
    def autorun?; @trigger == 1; end
    def parallel?; @trigger == 2; end
  end
  class System
    def initialize
      @game_title = ""; @version_id = 0; @japanese = true; @party_members = [1]; @currency_unit = ""
      @elements = [nil, ""]; @skill_types = [nil, ""]; @weapon_types = [nil, ""]; @armor_types = [nil, ""]
      @switches = [nil, ""]; @variables = [nil, ""]; @boat = RPG::System::Vehicle.new; @ship = RPG::System::Vehicle.new
      @airship = RPG::System::Vehicle.new; @title1_name = ""; @title2_name = ""; @opt_draw_title = true
      @opt_use_midi = false; @opt_transparent = false; @opt_followers = true; @opt_slip_death = false
      @opt_floor_death = false; @opt_display_tp = true; @opt_extra_exp = false; @window_tone = Tone.new(0, 0, 0)
      @title_bgm = RPG::BGM.new; @battle_bgm = RPG::BGM.new; @battle_end_me = RPG::ME.new; @gameover_me = RPG::ME.new
      @sounds = Array.new(24) { RPG::SE.new }; @test_battlers = []; @test_troop_id = 1; @start_map_id = 1
      @start_x = 0; @start_y = 0; @terms = RPG::System::Terms.new; @battler_name = ""; @battler_hue = 0
      @edit_map_id = 1; @magic_number = 0; @passages = Table.new(8192); @words = nil
    end
    attr_accessor :game_title, :version_id, :japanese, :party_members, :currency_unit, :elements, :skill_types, :weapon_types, :armor_types, :switches, :variables, :boat, :ship, :airship, :title1_name, :title2_name, :opt_draw_title, :opt_use_midi, :opt_transparent, :opt_followers, :opt_slip_death, :opt_floor_death, :opt_display_tp, :opt_extra_exp, :window_tone, :title_bgm, :battle_bgm, :battle_end_me, :gameover_me, :sounds, :test_battlers, :test_troop_id, :start_map_id, :start_x, :start_y, :terms, :battler_name, :battler_hue, :edit_map_id, :magic_number, :passages, :words, :battleback1_name, :battleback2_name, :battleback_name, :airship_name
    class Vehicle
      def initialize; @character_name = ""; @character_index = 0; @bgm = RPG::BGM.new; @start_map_id = 0; @start_x = 0; @start_y = 0; end
      attr_accessor :character_name, :character_index, :bgm, :start_map_id, :start_x, :start_y
    end
    class Terms
      def initialize
        @basic = Array.new(8) { "" }; @params = Array.new(8) { "" }; @etypes = Array.new(5) { "" }; @commands = Array.new(23) { "" }
      end
      attr_accessor :basic, :params, :etypes, :commands
    end
    class TestBattler
      def initialize; @actor_id = 1; @level = 1; @equips = [0, 0, 0, 0, 0]; end
      attr_accessor :actor_id, :level, :equips
    end
  end
  class AudioFile
    def initialize(name = "", volume = 100, pitch = 100); @name = name; @volume = volume; @pitch = pitch; end
    attr_accessor :name, :volume, :pitch
  end
  class BGM < AudioFile
    @@last = RPG::BGM.allocate rescue nil
    def self.stop; Audio.bgm_stop; @@last = RPG::BGM.new; end
    def self.fade(time); Audio.bgm_fade(time); @@last = RPG::BGM.new; end
    def self.last; @@last ||= RPG::BGM.new; end
    def play(pos = 0)
      if @name.empty? then Audio.bgm_stop; @@last = RPG::BGM.new
      else Audio.bgm_play("Audio/BGM/" + @name, @volume, @pitch, pos); @@last = self.clone end
    end
    def replay; play(@pos || 0); end
    def pos; @pos || 0; end
  end
  class BGS < AudioFile
    @@last = nil
    def self.stop; Audio.bgs_stop; @@last = RPG::BGS.new; end
    def self.fade(time); Audio.bgs_fade(time); @@last = RPG::BGS.new; end
    def self.last; @@last ||= RPG::BGS.new; end
    def play(pos = 0)
      if @name.empty? then Audio.bgs_stop; @@last = RPG::BGS.new
      else Audio.bgs_play("Audio/BGS/" + @name, @volume, @pitch, pos); @@last = self.clone end
    end
    def replay; play(@pos || 0); end
    def pos; @pos || 0; end
  end
  class ME < AudioFile
    def self.stop; Audio.me_stop; end
    def self.fade(time); Audio.me_fade(time); end
    def play; if @name.empty? then Audio.me_stop else Audio.me_play("Audio/ME/" + @name, @volume, @pitch) end; end
  end
  class SE < AudioFile
    def self.stop; Audio.se_stop; end
    def play; unless @name.empty? then Audio.se_play("Audio/SE/" + @name, @volume, @pitch) end; end
  end
end
""";
}
