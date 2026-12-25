p [1, "a", :b, 2.5, "cd"].grep(String)
p %w[apple banana cherry].grep(/an/)
p (1..10).grep(3..5) { |x| x * 2 }
p %w[a b c].grep_v("b")
