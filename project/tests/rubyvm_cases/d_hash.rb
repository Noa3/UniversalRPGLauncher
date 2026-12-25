h = {a: 1, b: 2, c: 3}
p h, h[:a], h[:z], h.fetch(:a), (h.fetch(:z) rescue "KeyError"), h.fetch(:z, 0), h.fetch(:z) { |k| k.to_s }, h.key?(:a), h.value?(2), h.keys, h.values, h.size, h.to_a, h.invert, h.key(2)
p h.map { |k, v| [k, v * 2] }.to_h, h.select { |k, v| v > 1 }, h.reject { |k, v| v > 1 }, h.min_by { |k, v| -v }, h.sort_by { |k, v| -v }, h.sum { |k, v| v }, h.count { |k, v| v.odd? }, h.find { |k, v| v == 2 }, h.each_with_object({}) { |(k, v), m| m[v] = k }
p h.merge({d: 4}), h.merge({a: 9}) { |k, o, n| o + n }, h.transform_values { |v| v * 10 }, h.transform_keys(&:to_s), h.to_a.transpose, h.any? { |k, v| v > 2 }, h.all? { |k, v| v > 0 }, h.partition { |k, v| v > 1 }, h.group_by { |k, v| v.odd? }
h2 = h.dup; h2[:d] = 4; h2.delete(:a); p h2, h; h2.each { |k, v| puts "#{k}: #{v}" }; h2.each_pair { |k, v| print k, v }; puts; h2.each_key { |k| print k }; h2.each_value { |v| print v }; puts
d = Hash.new(0); "hello".each_char { |c| d[c] += 1 }; p d, d["z"], d.length
e = Hash.new { |hash, k| hash[k] = k * 2 }; p e[3], e
l = Hash.new { |hh, k| hh[k] = [] }; l[:x] << 1; l[:x] << 2; p l
p h.each_with_index.map { |(k, v), i| [k, v, i] }, h.reduce(0) { |s, (k, v)| s + v }, h.first, h.first(2), h.min_by { |_, v| v }, h.sort { |(_, a), (_, b)| b <=> a }, h.sum { |_, v| v }
p({1 => "a", "k" => :v, nil => 1, [1] => 2, 1.5 => 3})
p h.dig(:a), {a: {b: {c: 1}}}.dig(:a, :b, :c), {a: [1, 2]}.dig(:a, 1), h.slice(:a, :b), h.except(:a), h.compact, {a: nil}.compact, h.empty?, {}.empty?, h.to_a.flatten, Hash[[[1, 2]]], Hash[1, 2, 3, 4]
p h == {c: 3, b: 2, a: 1}, h.eql?({}), h.equal?(h), h.hash == {a: 1, b: 2, c: 3}.hash
h.each { |pair| p pair }
h.delete_if { |k, v| v == 1 }; p h; h.keep_if { |k, v| v == 2 }; p h; h.clear; p h
i = {b: 1, a: 2}; p i.sort.to_h, i.min_by { |k, v| v }, i.sort_by { |k, v| k }.first, i.keys.sort, i.sum { |k, v| v }, i.map { |k, v| v }.max
p i.frozen?, i.freeze.frozen?
begin; i[:c] = 1; rescue => ex; puts ex.class, ex.message; end
s = {"x" => 1}; k = "y"; s[k] = 2; k << "z"; p s, s.keys.map(&:frozen?)
def kw(a, b = 2, *rest, c:, d: 4, **opts, &blk); [a, b, rest, c, d, opts]; end
p kw(1, c: 3), kw(1, 2, 3, 4, c: 5, e: 6), kw(*[1, 2], **{c: 3})
def opt(h = {}); h; end; p opt(a: 1), opt({b: 2}), opt
p h.respond_to?(:each), Hash.new.default, Hash.new(5).default
puts({a: 1}.to_s, {"a" => [1, {b: 2}]}.inspect)
