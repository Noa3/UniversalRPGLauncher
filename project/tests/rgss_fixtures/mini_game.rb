# Synthetic RGSS fixture game (own code, MIT): title screen -> map -> menu -> save/load.
# Works on XP, VX and VX Ace. Uses only Bitmap.new / Window / Tilemap, no image files.
$gen = defined?(RGSS_VERSION) ? (RGSS_VERSION.start_with?('3') ? :ace : :vx) : :xp
$save_file = 'Save1.dat'

class Game_Party
  attr_accessor :gold, :steps
  def initialize; @gold = 100; @steps = 0; end
end

class Window_Cmd < Window
  attr_reader :index
  def initialize(x, y, w, items)
    if $gen == :xp
      super()
      self.x = x; self.y = y; self.width = w; self.height = items.size * 32 + 32
    else
      super(x, y, w, items.size * 24 + 24)
    end
    @items = items; @index = 0
    skin = Bitmap.new(128, 128); skin.fill_rect(0, 0, 128, 128, Color.new(40, 40, 120, 255))
    self.windowskin = skin
    self.contents = Bitmap.new(w - 32, items.size * 32)
    refresh
  end
  def refresh
    contents.clear
    @items.each_with_index { |t, i| contents.draw_text(4, i * 32, contents.width - 8, 32, t) }
    cursor_rect.set(0, @index * 32, contents.width, 32)
  end
  def update
    super
    if Input.trigger?(Input::DOWN) then @index = (@index + 1) % @items.size; refresh end
    if Input.trigger?(Input::UP) then @index = (@index - 1) % @items.size; refresh end
  end
end

class Scene_Title
  def main
    @bg = Sprite.new
    @bg.bitmap = Bitmap.new(Graphics.width, Graphics.height)
    @bg.bitmap.fill_rect(0, 0, Graphics.width, Graphics.height, Color.new(10, 10, 60))
    @cmd = Window_Cmd.new(200, 200, 160, ['New Game', 'Continue'])
    Graphics.transition
    loop do
      Graphics.update; Input.update; @cmd.update
      if Input.trigger?(Input::C)
        if @cmd.index == 1 && File.exist?($save_file)
          File.open($save_file, 'rb') { |f| $party = Marshal.load(f) }
        else
          $party = Game_Party.new
        end
        $scene = Scene_Map.new; break
      end
    end
    Graphics.freeze
    @cmd.dispose; @bg.bitmap.dispose; @bg.dispose
  end
end

class Scene_Map
  def main
    ts = Bitmap.new(256, 32 * 8)
    ts.fill_rect(0, 0, 32, 32, Color.new(0, 160, 0))       # tile id 1 (VX/Ace: id 0 empty) -- grass
    if $gen == :xp
      @tm = Tilemap.new
      @tm.tileset = ts
      @tm.autotiles[0] = Bitmap.new(96, 128)
      @tm.map_data = Table.new(10, 8, 3)
      @tm.priorities = Table.new(384 + 8); @tm.priorities[384] = 0
      @tm.priorities[0] = 0
      10.times { |x| 8.times { |y| @tm.map_data[x, y, 0] = 384 } }
    else
      @tm = Tilemap.new
      @tm.bitmaps[4] = ts
      @tm.map_data = Table.new(10, 8, 4)
      @tm.flags = Table.new(8192)
      10.times { |x| 8.times { |y| @tm.map_data[x, y, 0] = 1536 } }
    end
    @hero = Sprite.new; @hero.bitmap = Bitmap.new(32, 32); @hero.bitmap.fill_rect(0, 0, 32, 32, Color.new(255, 255, 0)); @hero.z = 100
    @px = 4; @py = 4
    @hud = Window_Cmd.new(0, 0, 160, ['Gold'])
    Graphics.transition
    loop do
      Graphics.update; Input.update
      d = Input.dir4
      if d != 0
        @px += 1 if d == 6; @px -= 1 if d == 4; @py += 1 if d == 2; @py -= 1 if d == 8
        $party.steps += 1
      end
      @hero.x = @px * 32; @hero.y = @py * 32
      if Input.trigger?(Input::B)
        File.open($save_file, 'wb') { |f| Marshal.dump($party, f) }
      end
      if Input.trigger?(Input::A) then $scene = nil; break end
    end
    Graphics.freeze
    @tm.dispose; @hero.dispose; @hud.dispose
  end
end

$scene = Scene_Title.new
while $scene
  $scene.main
end
Graphics.transition(10) rescue nil
