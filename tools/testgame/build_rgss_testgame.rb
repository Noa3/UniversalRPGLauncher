# Builds the synthetic RGSS fixture game (project/tests/rgss_fixtures/mini_game.rb) for XP, VX and VX Ace.
# Usage: ruby tools/testgame/build_rgss_testgame.rb OUT_DIR   -> OUT_DIR/{xp,vx,ace}
# Own code, no third-party assets. Needs a real Ruby only to write the marshal/zlib Scripts file.
require 'zlib'
require 'fileutils'
out = ARGV[0] or abort 'usage: build_rgss_testgame.rb OUT_DIR'
src = File.read(File.expand_path('../../project/tests/rgss_fixtures/mini_game.rb', __dir__))
{ 'xp' => ['rxdata', 'RGSS104E.dll'], 'vx' => ['rvdata', 'RGSS202E.dll'], 'ace' => ['rvdata2', 'RGSS301.dll'] }.each do |name, (ext, dll)|
  dir = File.join(out, name)
  FileUtils.rm_rf(dir); FileUtils.mkdir_p(File.join(dir, 'Data'))
  File.write(File.join(dir, 'Game.ini'), "[Game]\nTitle=Fixture #{name}\nLibrary=#{dll}\nScripts=Data\\Scripts.#{ext}\n")
  File.binwrite(File.join(dir, dll), "MZ")
  File.binwrite(File.join(dir, 'Data', "Scripts.#{ext}"), Marshal.dump([[1, 'Main', Zlib::Deflate.deflate(src)]]))
end
