package {
    import flash.display.Loader;
    import flash.display.MovieClip;
    import flash.display.Sprite;
    import flash.events.Event;
    import flash.events.IOErrorEvent;
    import flash.events.KeyboardEvent;
    import flash.events.SecurityErrorEvent;
    import flash.events.UncaughtErrorEvent;
    import flash.net.SharedObject;
    import flash.net.URLLoader;
    import flash.net.URLLoaderDataFormat;
    import flash.net.URLRequest;
    import flash.system.ApplicationDomain;
    import flash.system.Capabilities;
    import flash.system.LoaderContext;
    import flash.system.fscommand;
    import flash.utils.ByteArray;
    import flash.utils.setTimeout;

    public class FlashProbe extends Sprite {
        private static var running:FlashProbe;
        private var stepIndex:int;
        private var toiResults:Array = [];

        public static function observeToi(shapeA:Object, shapeB:Object, alpha:Number):void {
            if (!running || !running.stepIndex) return;
            var car:Object = running.controller.cars[1];
            var tire:Object = car[String.fromCharCode(1, 3, 12, 14)];
            if (shapeB.m_body !== tire && shapeA.m_body !== tire) return;
            var other:Object = shapeA.m_body === tire ? shapeB.m_body : shapeA.m_body;
            var position:Object = other.GetPosition();
            var tag:Object = other.m_userData;
            running.toiResults.push([running.controller.frameNumber, running.stepIndex, position.x, position.y,
                tag && tag.acceleratorBlock ? "accelerator" : "other", alpha]);
        }

        private static var randomState:uint;
        private static var randomCalls:uint;
        public static function random():Number {
            randomState ^= randomState << 13;
            randomState ^= randomState >>> 17;
            randomState ^= randomState << 5;
            ++randomCalls;
            return Number(randomState) / 4294967296;
        }

        private var movieLoader:Loader;
        private var config:Object;
        private var levelXml:XML;
        private var inputs:ByteArray;
        private var controller:Object;
        private var raceLevel:Object;
        private var raceWorld:Object;
        private var keys:Object;
        private var rows:Array = [];
        private var watched:Array = [];
        private var checkpoints:Array = [];
        private var watchedInitial:Array = [];
        private var buttons:Array = [37, 39, 38, 65, 68, 87];
        private var previous:int = 0;
        private var processed:int = 0;
        private var advanceName:String = String.fromCharCode(1, 7, 11, 3);

        public function FlashProbe() {
            running = this;
            if (stage) loadConfig();
            else addEventListener(Event.ADDED_TO_STAGE, loadConfig);
        }

        private function loadConfig(event:Event = null):void {
            read("probe.json", false, gotConfig);
        }

        private function gotConfig(value:Object):void {
            config = JSON.parse(String(value));
            randomState = uint(config.seed);
            if (randomState == 0) randomState = 0x9e3779b9;
            read("level.xml", false, gotLevel);
        }

        private function gotLevel(value:Object):void {
            levelXml = new XML(String(value));
            read("controls.inputs", true, gotInputs);
        }

        private function gotInputs(value:Object):void {
            inputs = ByteArray(value);
            movieLoader = new Loader();
            movieLoader.contentLoaderInfo.addEventListener(Event.COMPLETE, ready);
            movieLoader.contentLoaderInfo.addEventListener(IOErrorEvent.IO_ERROR, failEvent);
            movieLoader.contentLoaderInfo.addEventListener(SecurityErrorEvent.SECURITY_ERROR, failEvent);
            movieLoader.uncaughtErrorEvents.addEventListener(UncaughtErrorEvent.UNCAUGHT_ERROR, uncaughtMovie);
            addChild(movieLoader);
            movieLoader.load(new URLRequest("reference.swf"), new LoaderContext(false, new ApplicationDomain(ApplicationDomain.currentDomain)));
        }

        private function ready(event:Event):void {
            try {
                var original:MovieClip = MovieClip(movieLoader.content);
                original.gotoAndStop(2);
                // End the original preloader through its own lifecycle before the race clock starts.
                var ad:Object = movieLoader.contentLoaderInfo.applicationDomain.getDefinition("MochiAd");
                ad.unload(original);
                setTimeout(startRace, 400);
            } catch (error:Error) {
                finish(error.getStackTrace());
            }
        }

        private function startRace():void {
            try {
                var original:MovieClip = MovieClip(movieLoader.content);
                original.stop();
                var domain:ApplicationDomain = movieLoader.contentLoaderInfo.applicationDomain;
                var game:Object = domain.getDefinition("NitromeGame");
                if (!game.transition) {
                    var transitionClass:Class = Class(domain.getDefinition("com.nitrome.game.Transition"));
                    game.transition = new transitionClass();
                }
                if (!game.sound_manager) {
                    var soundClass:Class = Class(domain.getDefinition("com.nitrome.game.SoundManager"));
                    game.sound_manager = new soundClass();
                }

                var content:MovieClip = new MovieClip();
                original.addChild(content);
                original.content = content;
                controller = domain.getDefinition("com.nitrome.flipside.Controller");
                keys = domain.getDefinition("com.nitrome.util.Key");
                if (controller.content) controller.endGame();
                randomState = uint(config.seed);
                if (randomState == 0) randomState = 0x9e3779b9;
                randomCalls = 0;
                controller.multiplayerGame = Boolean(config.dual);
                controller.startingLevel = int(config.track);
                controller.startingRawXML = levelXml;
                controller.startGame(content, false);
                controller.level.number = int(config.track);
                controller.level.totalLaps = int(config.laps);
                raceLevel = controller.level;
                raceWorld = controller.world;
                stage.removeEventListener(Event.ENTER_FRAME, controller[advanceName]);
                var selected:Array = (config.bodies || []) as Array;
                var node:Object = controller.world[String.fromCharCode(1, 1, 14, 12)];
                for (var bodyIndex:int = 0; node; bodyIndex++) {
                    if (selected.indexOf(bodyIndex) >= 0) {
                        watched.push([bodyIndex, node]);
                        watchedInitial.push([bodyIndex, body(node)]);
                    }
                    node = node.GetNext();
                }
                capture(0);
                advance();
            } catch (error:Error) {
                finish(error.getStackTrace());
            }
        }

        private function advance():void {
            try {
                MovieClip(movieLoader.content).stop();
                requireRace();
                var limit:int = Math.min(int(config.frames), int(inputs.length / 2));
                var batchEnd:int = Math.min(limit, processed + 800);
                while (processed < batchEnd && controller.gameplayRunning && !complete()) {
                    var first:int = inputs.readUnsignedByte();
                    var second:int = inputs.readUnsignedByte();
                    var mask:int = first | (second << 3);
                    for (var bit:int = 0; bit < buttons.length; ++bit) {
                        var flag:int = 1 << bit;
                        var code:uint = uint(buttons[bit]);
                        var down:Boolean = (mask & flag) != 0;
                        if (Boolean(keys.isDown(code)) != down) {
                            var kind:String = down ? KeyboardEvent.KEY_DOWN : KeyboardEvent.KEY_UP;
                            stage.dispatchEvent(new KeyboardEvent(kind, true, false, 0, code));
                        }
                        if (Boolean(keys.isDown(code)) != down)
                            throw new Error("The requested key did not reach the original input state.");
                    }
                    previous = mask;
                    stepFrame();
                    ++processed;
                    requireRace();
                    if (controller.frameNumber % int(config.stride) == 0 || controller.frameNumber == limit)
                        capture(mask);
                }
                if (processed < limit && controller.gameplayRunning && !complete()) {
                    if (config.progress) save("progress", {frame: processed});
                    setTimeout(advance, 1);
                } else {
                    if (rows[rows.length - 1][0] != controller.frameNumber) capture(previous);
                    finish(null);
                }
            } catch (error:Error) {
                finish(error.getStackTrace());
            }
        }

        private function requireRace():void {
            if (controller.level !== raceLevel || controller.world !== raceWorld || controller.demoGame
                || controller.level.number != int(config.track)
                || controller.multiplayerGame != Boolean(config.dual) || controller.frameNumber != processed) {
                throw new Error("The original race changed state unexpectedly at input frame " + processed + ".");
            }
        }

        private function stepFrame():void {
            var next:int = controller.frameNumber + 1;
            if (!(config.diagnose && next >= config.diagnose[0] && next <= config.diagnose[1])) {
                controller[advanceName](null);
                return;
            }

            // The original calls these same two methods five times; sample at their boundary.
            ++controller.frameNumber;
            for (var substep:int = 0; substep < 5; substep++) {
                stepIndex = substep + 1;
                controller.world.Step(1 / 25 / 5, 10 / 5);
                stepIndex = 0;
                checkpoint(substep, "physics");
                controller.level.advance();
                checkpoint(substep, "actors");
            }
            controller.updateCarRankings();
        }

        private function checkpoint(substep:int, phase:String):void {
            var car:Object = controller.cars[1];
            var parts:Array = [car.axle, car[String.fromCharCode(1, 3, 12, 14)], car[String.fromCharCode(1, 3, 12, 15)]];
            var contacts:Array = [];
            for (var contact:Object = controller.world.m_contactList; contact; contact = contact.m_next) {
                if (!contact.m_manifoldCount) continue;
                var first:Object = contact.m_shape1.m_body;
                var second:Object = contact.m_shape2.m_body;
                var part:int = parts.indexOf(first);
                var other:Object = second;
                if (part < 0) {
                    part = parts.indexOf(second);
                    other = first;
                }
                if (part < 0) continue;
                var m:Object = contact.GetManifolds()[0];
                var p:Object = m.points[0];
                var q:Object = other.GetPosition();
                contacts.push([part, q.x, q.y, m.normal.x, m.normal.y, p.normalImpulse, p.tangentImpulse, contact.m_toi]);
            }
            checkpoints.push([controller.frameNumber, substep + 1, phase, body(car.axle), car.axle.m_force.x, contacts]);
        }

        private function complete():Boolean {
            return controller.cars[0].finished && (!config.dual || controller.cars[1].finished)
                && controller.popup.isOpen;
        }

        private function capture(mask:int):void {
            var cars:Array = [];
            for each (var car:Object in controller.cars) {
                cars.push([body(car.axle), body(car[String.fromCharCode(1, 3, 12, 14)]),
                    body(car[String.fromCharCode(1, 3, 12, 15)]), car.lap, car.rank, car.nextGate.index,
                    car[String.fromCharCode(1, 3, 12, 3)], car[String.fromCharCode(1, 3, 12, 4)],
                    car[String.fromCharCode(1, 3, 14, 7)], car.aiInstruction]);
            }
            var obstacles:Array = [];
            for each (var pair:Array in watched) {
                obstacles.push([pair[0], body(pair[1])]);
            }
            rows.push([controller.frameNumber, mask, cars, obstacles]);
        }

        private function body(value:Object):Array {
            var position:Object = value.GetPosition();
            var velocity:Object = value.GetLinearVelocity();
            return [position.x, position.y, value.GetAngle(), velocity.x, velocity.y, value.GetAngularVelocity()];
        }

        private function finish(error:String):void {
            var seats:Array = [];
            if (controller && controller.cars) {
                for each (var car:Object in controller.cars) {
                    seats.push({lap: car.lap, gate: car.nextGate.index, rank: car.rank, finished: car.finished,
                        finishFrame: car.finished ? car.finishFrameNumber : null});
                }
            }
            save("result", {
                runtime: Capabilities.version, track: config ? config.track : 0,
                seed: config && config.seeded ? config.seed : null, randomCalls: randomCalls, randomState: randomState,
                error: error, bodies: watchedInitial, rows: rows, seats: seats,
                completed: !error && controller && complete(), frame: controller ? controller.frameNumber : null,
                consumedInputs: processed, checkpoints: checkpoints, toiCandidates: toiResults
            });
            fscommand("quit");
        }

        private function save(kind:String, value:Object):void {
            var payload:ByteArray = new ByteArray();
            payload.writeUTFBytes("FLIPSIDE_FLASH_TRACE\n" + JSON.stringify(value));
            payload.compress();
            var name:String = "flipside-reference-probe-" + (config ? config.run : "startup");
            var storage:SharedObject = SharedObject.getLocal(kind == "result" ? name : name + "-" + kind);
            storage.data.trace = payload;
            storage.flush();
            storage.close();
        }

        private function read(path:String, binary:Boolean, callback:Function):void {
            var loader:URLLoader = new URLLoader();
            if (binary) loader.dataFormat = URLLoaderDataFormat.BINARY;
            loader.addEventListener(Event.COMPLETE, function(event:Event):void {
                try {
                    callback(loader.data);
                } catch (error:Error) {
                    finish(error.getStackTrace());
                }
            });
            loader.addEventListener(IOErrorEvent.IO_ERROR, failEvent);
            loader.addEventListener(SecurityErrorEvent.SECURITY_ERROR, failEvent);
            loader.load(new URLRequest(path));
        }

        private function failEvent(event:Event):void {
            finish(event.toString());
        }

        private function uncaughtMovie(event:UncaughtErrorEvent):void {
            event.preventDefault();
            finish("Original startup: " + event.error);
        }
    }
}
