def m1; yield 1, 2; end; m1 { |a, b| p [a, b] }; m1 { |a| p a }; m1 { |*a| p a }; m1 { |a, (b, c)| p [a, b, c] }
def m2(&b); b; end; pr = m2 { |x| x * 2 }; p pr.call(3), pr.(4), pr[5], pr.arity, pr.lambda?, proc { |a, b| }.arity, lambda { |a, b| }.arity, proc { |*a| }.arity
l = lambda { |x| return x * 2; 99 }; p l.call(2)
def m3; [1, 2, 3].each { |x| return x * 10 if x == 2 }; :none; end; p m3
def m4; r = [1, 2, 3].map { |x| next 0 if x == 2; x }; r; end; p m4
p [1, 2, 3].each { |x| break x * 100 if x == 2 }
i = 0; i += 1 while i < 5; p i; i -= 1 until i <= 2; p i
begin; i += 10; end while i < 5; p i
for k in 1..3 do print k; end; puts; for a, b in [[1, 2], [3, 4]]; print a + b; end; puts
loop do i += 1; break if i > 20; end; p i
r = loop do break 42 end; p r
p (1..3).each_with_object([]) { |x, acc| acc << x }, 5.times.map { |x| x * x }
n = 15; puts(if n % 15 == 0 then "FizzBuzz" elsif n % 3 == 0 then "Fizz" else n end)
puts n > 10 ? "big" : "small", (n > 10 and n < 20), (not n.zero?), (n.zero? or n.positive?)
puts "unless" unless n < 0
x = case n when 1, 2 then "low" when 3..14 then "mid" when Integer then "int" else "other" end; p x
x = case "hello" when /^h/ then "h-word" when String then "str" end; p x
x = case when n < 10 then "<10" when n < 20 then "<20" end; p x
x = case :sym when :a, :sym then 1 end; p x
x = case 5 when ->(v) { v > 3 } then "gt3" end; p x
def t; yield; rescue ArgumentError => e; puts "AE:#{e.message}"; :rescued; else; :else; ensure; puts "ensure"; end
p t { raise ArgumentError, "x" }, t { 1 }
def t2; return 1; ensure; puts "e2"; end; p t2
begin; Integer("z"); rescue ArgumentError, TypeError => e; puts e.message; end
begin; 1 / 0; rescue ZeroDivisionError => e; puts e.message, e.class.ancestors.first(3).inspect; end
begin; [].fetch(1); rescue IndexError => e; puts e.message; end
begin; {a: 1}.fetch(:b); rescue KeyError => e; puts e.message; end
begin; nil.foo; rescue NoMethodError => e; puts e.message; end
begin; raise "plain"; rescue => e; puts e.class, e.message, e.is_a?(StandardError); end
class MyErr < StandardError; def initialize(m = "custom default"); super; end; end
begin; raise MyErr; rescue MyErr => e; puts e.message; end
begin; raise MyErr, "given"; rescue => e; puts e.message; end
begin; raise MyErr.new("obj"); rescue => e; puts e.message; end
n = 0; begin; n += 1; raise "again" if n < 3; puts "done #{n}"; rescue; retry; end
p (raise "x" rescue "inline")
def deep(n); n == 0 ? raise("deep") : deep(n - 1); end; begin; deep(5); rescue => e; puts e.message; end
p catch(:done) { 10.times { |i| throw :done, i if i == 3 }; :never }
begin; raise Exception, "exc"; rescue Exception => e; puts e.message; end
e = (raise "a" rescue $!); p e.class, e.message, e.backtrace.class
begin; begin; raise "inner"; ensure; puts "ens1"; end; rescue => e; puts "outer #{e.message}"; end
begin; raise TypeError.new("te"); rescue ArgumentError; puts "no"; rescue TypeError => e; puts "yes #{e.message}"; end
x = begin; 1; rescue; 2; else; 3; ensure; 4; end; p x
def blk_given; block_given? ? yield : :none; end; p blk_given, blk_given { :y }
def ret_multi; return 1, 2; end; a, b = ret_multi; p a, b, ret_multi
$g = 5; def rg; $g += 1; end; rg; p $g
p __method__.inspect, [1, 2, 3].frozen?
counter = 0; inc = -> { counter += 1 }; 3.times(&inc) rescue 3.times { inc.call }; p counter
add = ->(a, b = 2) { a + b }; p add.(1), add.curry.arity, add.call(1, 5), add.to_proc.call(3), (add >> ->(x) { x * 10 }).call(1)
compose = method(:puts) << ->(x) { x.to_s + "!" }; compose.call(5)
gen = Enumerator.new { |y| y << 1; y << 2; y.yield 3 }; p gen.to_a, gen.next, gen.next, gen.next, (gen.next rescue "stop"), gen.take(2)
fibs = Enumerator.new { |y| a, b = 0, 1; loop { y << a; a, b = b, a + b } }; p fibs.take(10), fibs.lazy.select(&:even?).first(4)
e = [1, 2, 3].each; p e.next, e.next, e.next; begin; e.next; rescue StopIteration; puts "end"; end
puts [1, 2, 3].each_slice(2).map { |a| a.sum }.inspect, (1..6).each_cons(2).to_a.length
p ObjectSpace.class, __FILE__.class, $0.class, [__LINE__]
puts "a".."e", ("a".."e").to_a.inspect, ("a".."e").include?("c"), (1.0..2.0).include?(1.5), (1..10) === 5, (1...10).size, (1..10).sum, ('a'..'zz').count
p 5.times.to_a.reverse, 1.step(2, 0.5).to_a, (1..2).step(0.5).to_a, 3.downto(1).map { |x| x }
a = [1, 2, 3]; b = a; b << 4; p a, a.equal?(b); c = a.dup; c << 5; p a, c
def mod!(s); s << "!"; end; s = "hi"; mod!(s); p s
$stdout.puts "stdout"; STDOUT.print "x\n"; puts [1, [2, [nil]]]; print "a", "b\n"; puts nil, [nil], true; p; p 1, 2; pp({a: 1})
puts "%s" % :sym, "#{nil}|#{true}|#{:s}|#{1.0}|#{[1, "a"]}|#{{a: 1}}"
