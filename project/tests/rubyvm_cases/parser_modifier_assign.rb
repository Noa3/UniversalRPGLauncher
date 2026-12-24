class G; def self.make; new; end; end
@i = nil
@i = G.make if @i == nil
puts @i.class
def ok?; true; end
v = ok? ? 1 : 2
puts v
@a = nil; @b = nil
x = true && @a = 5
puts x, @a
y = false || @b = 7
puts y, @b
