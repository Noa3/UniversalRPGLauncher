s = "Hello, World"
p s.length, s.upcase, s.downcase, s.swapcase, s.reverse, s[0], s[-1], s[0,5], s[0..4], s[7..], s[/W\w+/], s.index("o"), s.rindex("o")
p s.sub("World", "Ruby"), s.gsub("o", "0"), s.gsub(/[aeiou]/) { |m| m.upcase }, s.gsub(/(l+)/, '<\1>'), s.tr('lo', 'xy'), s.delete('l'), s.squeeze('l'), s.count('lo')
p s.start_with?("Hell"), s.end_with?("d"), s.include?("lo, "), s =~ /W/, $~[0], $`, $'
p s.split(", "), s.split(""), "a b  c".split, "a,b,,c,,".split(","), "a,b,,c,,".split(",", -1), "abc".chars, "a\nb\n".lines
p s.center(20, '*'), s.ljust(15, '.'), s.rjust(15), "  x ".strip, " x ".lstrip, " x ".rstrip, "abc\n".chomp, "abc".chop, "abc".succ, "az".succ, "zz".succ, "a9".succ
p "abc" * 3, "a" + "b", "abc" <=> "abd", "a".eql?("a"), "a".equal?("a"), "abc".hash == "abc".hash
p "snake_case_word".split('_').map(&:capitalize).join, "CamelCase".gsub(/([A-Z])/) { "_" + $1.downcase }
p "hello world".scan(/o/), "a1b22c333".scan(/\d+/), "k1=v1;k2=v2".scan(/(\w+)=(\w+)/)
p "abc".each_char.to_a, "abc".bytes, "é".bytes, "日本語".length, "日本語".bytesize, "日本語".reverse
p "title case".capitalize, "x".ord, "abc".sum, "hello"[1..-2], "hello"[10], "hello"[2..10], "hello"[5], "hello"[5..], "hello"[6..]
t = "abc"; t << "def"; t.concat("g"); t.insert(1, "X"); p t; t[0] = "Z"; p t; t[1..2] = ""; p t
p "%.2f" % 3.14159, "abc".to_sym, :abc.to_s, :"a b".inspect, "a\tb\\n\"".inspect, 'it''s', "a#{1}b", 'a#{1}b'
p "abc".frozen?, "abc".dup.frozen?, :a.to_proc.call("x") rescue p $!
p "line1\nline2".each_line.map(&:chomp), "ab".unpack("C*"), [65,66].pack("C*"), "a-b_c d".split(/[-_ ]/)
p "hello %s you are %d" % ["Bob", 30], "abc".between?("abb", "abd"), "abc".casecmp("ABC"), "abc".casecmp?("ABC")
p "x".encoding.to_s rescue p 1
puts "a\\b", 'a\\b', "tab\there", 'single\n'
puts <<~HD
  indented
    more
  back
HD
puts <<-EOS
    keep
    EOS
v = 5
puts "val: #{v > 3 ? "big" : "small"} #{"nested #{v}"}"
p "abc".match(/(?<x>b)/)[:x], "abc".match(/z/), "foo.bar".sub(".", "-"), "a.b".split("."), "3 apples".to_i, "1,234".delete(",").to_i
p "%s" % nil, "%s" % [[1,2]], "abc".to_s.object_id == "abc".object_id
