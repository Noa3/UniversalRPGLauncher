f = Fiber.new do |a|
  puts "start #{a}"
  b = Fiber.yield 1
  puts "got #{b}"
  c = Fiber.yield 2
  puts "got #{c}"
  :done
end
p f.resume(10)
p f.resume(20)
p f.alive?
p f.resume(30)
p f.alive?
begin; f.resume; rescue => e; puts e.class, e.message; end
g = Fiber.new { raise ArgumentError, "boom" }
begin; g.resume; rescue => e; puts e.class, e.message; end
h = Fiber.new { x = 0; loop { x += 1; Fiber.yield x } }
p [h.resume, h.resume, h.resume]
