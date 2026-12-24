puts [1,2,3].frozen?, "a".frozen?, :a.frozen?, 1.frozen?, nil.frozen?
p 1.is_a?(Integer), 1.is_a?(Numeric), 1.is_a?(Comparable), "x".respond_to?(:upcase), nil.respond_to?(:foo)
p 5.between?(1,10), 5.clamp(1,3), -5.abs, 5.0.floor, 5.7.round, 5.5.round, -5.5.round, 5.45.round(1), 10.fdiv(4)
p 7 / 2, -7 / 2, 7 % 3, -7 % 3, 7.remainder(-3), 2 ** 0.5, 10.pow(3, 7)
p 1_000_000, 0x1f, 0b101, 0o17, 1e3, 1.5e-3
p Integer("42"), Float("3.5"), "12abc".to_i, "abc".to_i, "3.7xyz".to_f, "0x1A".hex
p 3.times.to_a, 1.upto(4).to_a, 4.downto(1).to_a, 1.step(10, 3).to_a, 10.0.step(11.0, 0.5).to_a
p 255.to_s(2), 255.to_s(16), "ff".to_i(16), 65.chr, "A".ord
p 10.gcd(4), 10.lcm(4), 5.pred, 5.succ, 3.zero?, 0.zero?, 3.positive?, -3.negative?
p 3.14.truncate, 3.99.to_i, -3.5.ceil, 3.2.ceil, 1234.5678.round(2), 1234.5678.round(-2), 1234.round(-2)
p 1.0/0, -1.0/0, (0.0/0).nan?
p 100.digits, 12345.digits
p Float::INFINITY > 10**100
x = 5
x += 1; x -= 2; x *= 3; x /= 2; x **= 2; x %= 7
p x
a = nil
a ||= 5; a &&= a + 1
p a
p (1 <=> 2), ("a" <=> "b"), ([1,2] <=> [1,3]), (nil <=> 1)
puts 1.0, 2.50, 1e20, 1e-5, 123456789.123456789, 1e100, 3.0e-10
p 0.1 + 0.2, 1.23456789012345678, 100.0, 1e15, 1e16
puts "%d %5d %-5d| %05d %x %o %b %e %10.3f %s %p %%" % [1, 2, 3, 4, 255, 8, 5, 12345.678, 3.14159, "s", "p"]
puts "%s and %s" % %w[a b], "%-8s|" % "ab", "%+d" % 5, "%.3s" % "abcdef", "%c" % 65
puts format("%08.3f", 3.14159), format("%3d%%", 50)
