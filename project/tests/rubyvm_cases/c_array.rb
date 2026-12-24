a = [5, 3, 8, 1, 9, 2]
p a.sort, a.sort { |x, y| y <=> x }, a.sort_by { |x| -x }, a.min, a.max, a.sum, a.minmax, a.min(2), a.max(2), a.take(2), a.drop(4), a.first, a.last(2)
p a.select(&:even?), a.reject(&:even?), a.partition { |x| x > 4 }, a.group_by(&:odd?), a.each_slice(2).to_a, a.each_cons(3).to_a, a.each_with_index.map { |x, i| x * i }
p a.inject { |s, x| s + x }, a.inject(10) { |s, x| s + x }, a.inject(:*), a.reduce(1, :+), a.count(&:even?), a.count(3), a.find { |x| x > 5 }, a.find_index(8), a.index { |x| x > 5 }
p a.include?(3), a.any? { |x| x > 8 }, a.all? { |x| x > 0 }, a.none?(&:zero?), a.one? { |x| x == 3 }, a.map.with_index { |x, i| [i, x] }.first(2), a.each_with_object([]) { |x, m| m << x * 2 }
p a.zip(a.rotate), a.reverse, a.rotate(2), a.rotate(-1), a.shuffle.length, a.sample.class, a.values_at(0, 2, -1, 10), a.dig(0), a.fetch(1), (a.fetch(100) rescue "err"), a.fetch(100, :d)
b = a.dup; b.push(7).unshift(0); b << 4; p b; p b.pop, b.shift, b; b.insert(2, :x, :y); p b; b.delete(:x); b.delete_at(2); p b; b.concat([1, 2]); p b.uniq, b.compact, b.flatten
p [1, [2, [3, [4]]]].flatten, [1, [2, [3, [4]]]].flatten(1), [nil, 1, nil].compact, [3, 1, 2].sort.reverse, [1, 2, 2, 3, 3, 3].tally, [1, 2, 3, 4].each_slice(2).map(&:sum)
p [1,2,3] + [4], [1,2,3] - [2], [1,2] * 2, [1,2,3] & [2,3,4], [1,2] | [2,3], [[1,2],[3,4]].transpose, [1,2,3].product([4,5]).length, [1,2,3].combination(2).to_a, [1,2,3].permutation(2).count
p (1..10).step(3).to_a, (1..10).each_slice(4).to_a, [1,2,3].cycle.first(7), [1,2,3,4].take_while { |x| x < 3 }, [1,2,3,4].drop_while { |x| x < 3 }, %w[a b c].each_with_index.to_a, %w[x y z].join("-"), [1,[2,3]].join(",")
p ["b", "a"].max, ["bb", "a"].max_by(&:length), ["bb", "a"].min_by(&:length), [1,2,3].sum { |x| x * 2 }, [0.1,0.2,0.3].sum, [1, 2.5].sum, ["a","b"].sum("")
p Array.new(3), Array.new(3, 0), Array.new(3) { |i| i * i }, Array(nil), Array([1]), Array(1..3), [0] * 3, (1..3).map { |x| [x] * x }
p [3,1,2].sort!.first, [1,2,3].map! { |x| x * 2 }, [1,2,3,4].select! { |x| x > 2 }, [1,2,3].reject! { |x| x > 5 }, [1,2,3].keep_if { |x| x > 1 }, [1,2,3].delete_if { |x| x > 1 }
p [1,2,3].each_entry.to_a rescue p 0
x, *y = [1, 2, 3]; p x, y
*x, y = [1, 2, 3]; p x, y
x, (y, z), w = 1, [2, 3], 4; p [x, y, z, w]
f = [[1, :a], [2, :b]]; f.each { |n, s| print n, s, "\n" }
p f.map { |n, s| "#{n}#{s}" }, f.to_h, f.assoc(2), f.flat_map { |n, s| [n] * n }
p [1,2,3,4,5][1..3], [1,2,3,4,5][1...-1], [1,2,3,4,5][-2..], [1,2,3][5], [1,2,3][1,5], [1,2,3][3,1], [1,2,3][4,1], [][0], [].first, [].last, [].max, [].sum, [].inject(:+)
c = [1,2,3]; c[5] = 6; p c; c[1..2] = [9]; p c; c[0,0] = [7,8]; p c
p [[3, "c"], [1, "a"], [2, "b"]].sort, [[1, 2], [1, 1]].sort, [0.5, 1, 0.25].sort, ["b", "B", "a"].sort, ["b", "B", "a"].sort_by(&:downcase)
p (1..Float::INFINITY).lazy.map { |x| x * 2 }.select { |x| x % 3 == 0 }.first(3)
p [1,2,3].each_with_index.select { |x, i| i > 0 }, [4,5].each.with_index(1).to_a
p a.frozen?, a.freeze.frozen?
begin; a << 1; rescue => e; puts e.class, e.message; end
p [1,2,3].inspect, [1,2,3].to_s, [nil, true, "s", :s, 1.5, [1], {a: 1}].to_s
