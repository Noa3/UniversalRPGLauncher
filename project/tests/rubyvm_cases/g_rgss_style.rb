module RPG
  class Actor
    def initialize; @id = 0; @name = ""; @class_id = 1; @exp_basis = 30; end
    attr_accessor :id, :name, :class_id, :exp_basis
  end
  class Item; attr_accessor :id, :name, :price; def initialize; @id=0; @name=""; @price=0; end; end
end
class Game_Actor
  attr_reader :hp, :maxhp
  def initialize(actor_id)
    @actor = RPG::Actor.new; @actor.id = actor_id; @hp = 100; @maxhp = 100; @states = []
  end
  def hp=(v); @hp = [[v, 0].max, @maxhp].min; end
  def name; @actor.name; end
  def dead?; @hp == 0; end
  def add_state(id); @states.push(id) unless @states.include?(id); end
end
class Game_Party
  def initialize; @actors = []; @gold = 0; @items = {}; end
  attr_accessor :gold
  def gain_item(id, n); @items[id] = [[item_number(id) + n, 0].max, 99].min; end
  def item_number(id); @items.include?(id) ? @items[id] : 0; end
  def add(a); @actors << a; end
  def each; @actors.each { |a| yield a }; end
  def members; @actors; end
end
$game_party = Game_Party.new
$game_party.add(Game_Actor.new(1)); $game_party.add(Game_Actor.new(2))
$game_party.gain_item(1, 5); $game_party.gain_item(1, 100); $game_party.gain_item(2, -3)
p $game_party.item_number(1), $game_party.item_number(2)
$game_party.members[0].hp -= 30; $game_party.members[1].hp -= 500
p $game_party.members.map { |a| [a.hp, a.dead?] }
class Scene_Base
  def main; start; loop { update; break if @done }; terminate; end
  def start; @frames = 0; end
  def update; @frames += 1; @done = true if @frames >= 3; end
  def terminate; puts "terminated after #{@frames}"; end
end
class Scene_Title < Scene_Base
  def start; super; puts "title start"; end
  def update; super; puts "tick #{@frames}"; end
end
Scene_Title.new.main
class Window_Base
  def initialize(x, y, w, h); @x, @y, @width, @height = x, y, w, h; @contents = []; end
  def draw_text(x, y, w, h, s, align = 0); @contents << [x, y, s, align]; end
  def contents; @contents; end
end
w = Window_Base.new(0, 0, 100, 50); w.draw_text(0, 0, 100, 24, "Hello"); w.draw_text(0, 24, 100, 24, "World", 2); p w.contents
a = Marshal.load(Marshal.dump($game_party)); a.gain_item(1, 1); p a.item_number(1), $game_party.item_number(1)
data = Marshal.dump([1, "two", :three, 4.5, nil, true, {a: [1, 2]}, 2**70, -300, 300000, "é"]); p data.bytesize, Marshal.load(data)
p Marshal.dump("abc").bytes, Marshal.dump(:sym).bytes, Marshal.dump(300).bytes, Marshal.dump([1, 1.5]).bytes, Marshal.dump({1 => 2}).bytes
S = Struct.new(:a, :b); s = Marshal.load(Marshal.dump(S.new(1, [2]))); p s, s.b
p Marshal.dump(RPG::Item.new).bytes.length, Marshal.load(Marshal.dump(RPG::Item.new)).price
x = "shared"; arr = [x, x]; r = Marshal.load(Marshal.dump(arr)); p r[0].equal?(r[1])
p [1, 2, 3].to_s, "%s" % [[1, 2]], format("%-10s|%5.1f|", "ab", 2.345), "%03d" % 7
$data_items = [nil] + (1..3).map { |i| i2 = RPG::Item.new; i2.id = i; i2.name = "Item#{i}"; i2.price = i * 100; i2 }
puts $data_items.compact.map { |i| "#{i.id}:#{i.name}:#{i.price}" }.join(", ")
p $data_items.compact.sort_by { |i| -i.price }.map(&:name), $data_items.compact.sum { |i| i.price }, $data_items.compact.max_by(&:price).name
def rand_between(a, b); a + rand(b - a + 1); end; srand(1); p rand_between(1, 6).between?(1, 6), rand.class, rand(10).class
bits = 0b1010; p bits & 0b0110, bits | 1, bits ^ 0b1111, ~bits, bits << 2, bits >> 1, bits[1], bits.to_s(2).rjust(8, "0")
p Time.now.class, (Time.now - Time.now).class, Time.at(0).utc.year, Time.at(86400).utc.strftime("%Y-%m-%d %H:%M:%S")
$k = {}; $k[:x] = 1; p $k
p eval("1 + 2"), eval("[1,2].map { |q| q * 2 }"), binding.class rescue p $!.class
p instance_eval { self.class }, Object.new.instance_eval { @z = 5; @z }, Game_Actor.class_eval { self.name }
p 3.times.map { |i| i.to_s }.join, (1..3).inject(:+), %w[a b].each_with_index.map { |s, i| "#{i}#{s}" }, [[1, 2], [3]].sum([])
p "RGSS".downcase.to_sym, :abc <=> :abd, :a.to_proc.call({a: 1}) rescue p $!.class
p [0.1, 0.2, 0.3].map { |f| (f * 10).round }, 7.0.to_i, 1234567.to_s.reverse.scan(/\d{1,3}/).join(",").reverse
p "a b c".split.each_slice(2).map { |x| x.join("+") }, "snake_case".split("_").map.with_index { |w, i| i == 0 ? w : w.capitalize }.join
alias old_puts puts; def puts(*a); old_puts("[log]", *a); end; puts "x"
p (1..3).zip(4..6), [3, 1, 2].sort.reverse!, [1, 2, 3, 4].each_slice(2).to_h { |a, b| [a, b] }
p __FILE__.class, defined?(Win32API).inspect, Object.const_defined?(:Foo), Object.const_get(:RPG).class, RPG.constants.sort
p [1, 2, 3].each_with_index.to_a.flatten.each_slice(3).map(&:first)
p "Hello World".each_char.select { |c| c =~ /[aeiou]/i }.size, "hello"*0, "abc".succ, "Az".succ, "zz99".succ, "a".ord.chr
printf("%d items\n", 3); $stdout.printf("%s\n", "ok"); puts "%.1f%%" % 99.5; puts "#{'%02d' % 5}:#{'%02d' % 7}"
p 10.0.to_s, 10.5.to_s, 3.0e5.to_s, 1e-4.to_s, (10 ** 20).to_s, (10 ** 20).class, 12345678901234567890.class, 2 ** 64, -(2 ** 64), (2 ** 64) / 3, (2 ** 64) % 1000, 100.to_f / 3
