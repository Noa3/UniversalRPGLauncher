module Greet
  def greet; "Hi #{name}"; end
  def self.included(base); base.extend(ClassMethods); end
  module ClassMethods; def make(*a); new(*a); end; end
end
class Person
  include Greet
  include Comparable
  attr_reader :name, :age
  @@count = 0
  SPECIES = "human"
  class << self; attr_accessor :registry; def count; @@count; end; end
  self.registry = []
  def initialize(name, age); @name, @age = name, age; @@count += 1; Person.registry << self; end
  def <=>(o); age <=> o.age; end
  def to_s; "#{name}(#{age})"; end
  def inspect; "#<P #{name}>"; end
  def ==(o); o.is_a?(Person) && name == o.name; end
  alias_method :nm, :name
  protected def secret; 42; end
  private
  def hidden; 1; end
  public
  def peek(o); o.secret; end
end
class Student < Person
  def initialize(name, age, school); super(name, age); @school = school; end
  def to_s; super + "@#{@school}"; end
end
a = Person.make("Al", 30); b = Student.new("Bo", 20, "MIT")
puts a, b, a > b, [a, b].min, [a, b].sort.map(&:to_s).inspect, Person.count, a.greet, b.nm, a.peek(b)
p a.is_a?(Greet), b.is_a?(Person), b.instance_of?(Person), Student.ancestors.first(4), Student.superclass, Person.instance_methods(false).sort.first(3), a.respond_to?(:hidden), a.respond_to?(:secret), Person::SPECIES, Person.registry
begin; a.hidden; rescue NoMethodError => e; puts e.message; end
begin; a.secret; rescue NoMethodError => e; puts e.message; end
begin; a.nope; rescue NoMethodError => e; puts e.message; end
begin; nope_var; rescue NameError => e; puts e.message, e.class; end
begin; Person.new; rescue ArgumentError => e; puts e.message; end
p a.send(:hidden), a.public_send(:name), a.instance_variable_get(:@age), a.method(:greet).call, a.frozen?, a.dup.name, a == a.dup, a.equal?(a.dup), a.hash == a.hash
class Person; def extra; "extra"; end; end; puts a.extra
class Integer; def double; self * 2; end; end; p 4.double
class String; def shout; upcase + "!"; end; end; p "hi".shout
class Array; def second; self[1]; end; end; p [1, 2, 3].second
o = Object.new; def o.sing; "la"; end; p o.sing, o.singleton_methods
class Meta
  [:a, :b].each { |n| define_method("get_#{n}") { n } }
  def method_missing(n, *args); n.to_s.start_with?("x_") ? "mm:#{n}:#{args}" : super; end
  def respond_to_missing?(n, p = false); n.to_s.start_with?("x_") || super; end
end
m = Meta.new; p m.get_a, m.x_foo(1), m.respond_to?(:x_y), (m.zzz rescue "NoMethod")
p m.methods.include?(:get_b), Meta.method_defined?(:get_a)
class Stack; include Enumerable; def initialize(*a); @a = a; end; def each(&b); @a.each(&b); self; end; end
s = Stack.new(3, 1, 2); p s.sort, s.map { |x| x + 1 }, s.include?(2), s.min, s.first, s.first(2), s.to_a, s.select(&:odd?), s.inject(:+), s.sort_by { |x| -x }, s.each_slice(2).to_a, s.zip(s.to_a), s.count, s.entries, s.min_by { |x| x }, s.reduce(:+), s.each_with_index.to_a, s.lazy.map { |x| x * 2 }.to_a
module Util; def self.helper(x); x * 2; end; PI2 = 6.28; def util_inst; :u; end; module_function; def mf; :mf; end; end
p Util.helper(2), Util::PI2, Util.mf, Util::helper(1)
class Pt; attr_accessor :x, :y; def initialize(x = 0, y = 0); @x, @y = x, y; end; def +(o); Pt.new(x + o.x, y + o.y); end; def -@; Pt.new(-x, -y); end; def [](i); i == 0 ? x : y; end; def to_s; "(#{x},#{y})"; end; def coerce(n); [Pt.new(n, n), self]; end; def each; yield x; yield y; end; end
q = Pt.new(1, 2) + Pt.new(3, 4); puts q, -q, q[1]
puts Pt.new.inspect =~ /#<Pt:0x[0-9a-f]+ @x=0, @y=0>/ ? "insp ok" : Pt.new.inspect
S3 = Struct.new(:a, :b) do def sum; a + b; end; end; s3 = S3.new(1, 2); p s3.sum, s3.to_a, s3 == S3.new(1, 2), s3.a; s3.a = 5; p s3; x, y = *s3; p x, y
P2 = Struct.new(:x, :y, keyword_init: true); p P2.new(x: 1, y: 2)
p defined?(foo), defined?(p), defined?(String), defined?(@a), defined?(a), defined?(3 + 3), defined?(yield), defined?(super)
p Comparable.instance_methods.sort.first(3), Kernel.respond_to?(:puts, true)
p a.class, a.class.class, Person.name, Module.new.class, Class.new(Person).superclass, Class.new { def hi; 1; end }.new.hi
puts a.instance_of?(Person), Person === a, Integer === 3, (1..3) === 2, /a/ === "cat", :a === :a, String === "s", Object.new.singleton_class.class
p ObjectSpace.respond_to?(:each_object), 5.instance_of?(Integer), 5.class, 5.0.class, nil.class, true.class, :a.class, (1..2).class, [].class, {}.class, "".class, 1.method(:+).call(2), [1,2].method(:map).arity
