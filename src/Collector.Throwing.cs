using System.Diagnostics;

namespace KotamonAutopilot
{
    // Throwing full bags into the compactor. The game pays a bonus that grows with the distance, so the mod:
    //   1. looks for the best paying spot with a clear path to the compactor;
    //   2. teleports there and releases the bag;
    //   3. gives the bag the exact speed needed to reach the opening, and corrects it in flight.
    // If a bag misses, it is dropped into the compactor anyway, so it is never lost.
    public partial class Collector
    {
        private enum ThrowStep
        {
            None,
            Release,        // in position, about to let the bag go
            Launch,         // released, waiting to give it its speed
            Flying,
            Assisted        // missed: the bag was dropped into the compactor from above
        }

        // An arc that has missed: not used again for a while.
        private class FailedThrow { public float Until, Angle; public Vector3 Feet; }

        private const float HandHeight = 1.4f;
        private static readonly float[] ThrowAngles = { 35f, 45f, 25f, 55f, 65f, 15f, 72f, 8f };    // in order of preference

        // The throw in progress.
        private ThrowStep _throwStep;
        private BagPickup _thrownBag;
        private float _throwDeadline;       // when to stop waiting for the current step
        private float _throwArrival, _throwSpeed;

        // The chosen spot.
        private Vector3 _throwFeet, _throwTarget;
        private float _throwAngle;
        private int _throwReward;
        private string _loggedSpot = "";

        // The game measures from the bag in hand, not from the feet: corrected on the first throw.
        private float _bagOffset = 0.6f;
        private int _bagLayer = -1;         // physics layer of a bag in flight, unknown until the first throw

        // Failures: five misses in a row turn throwing off for ten minutes.
        private readonly List<FailedThrow> _failedThrows = new List<FailedThrow>();
        private int _misses;
        private bool _throwingOff;
        private float _retryThrowing;

        // For the log only: what blocks the arcs, and the path of the last bag.
        private readonly Dictionary<string, int> _blockers = new Dictionary<string, int>();
        private string _trail = "";
        private float _nextTrail, _closest;

        // ---------- Choosing the spot ----------

        // Finds the reachable spot with the highest bonus and a clear path. False if there is none.
        private bool FindThrowSpot()
        {
            _throwReward = 0;
            _blockers.Clear();
            if (!LoadConfig() || _config.DistanceSettings == null) return false;
            var settings = _config.DistanceSettings;
            Vector3 compactor = _compactor.transform.position;
            Bounds junkyard = JunkyardArea(compactor);
            List<Vector3> targets = ThrowTargets();
            int bagLayers = BagLayers(), tested = 0;
            var timer = Stopwatch.StartNew();

            // Best paying distances first, all around the compactor: stop at the first clear path.
            foreach (float distance in PayingDistances(settings))
            {
                for (int degrees = 0; degrees < 360 && _throwReward == 0; degrees += 2)
                {
                    Vector3 direction = Quaternion.Euler(0f, degrees, 0f) * Vector3.forward;
                    Vector3 point = compactor + direction * (distance + _bagOffset);
                    if (point.x < junkyard.min.x || point.x > junkyard.max.x || point.z < junkyard.min.z || point.z > junkyard.max.z) continue;
                    Vector3 feet = GroundAt(point, compactor.y);
                    if (!IsRoomToThrow(feet, compactor.y, bagLayers)) continue;
                    int reward = settings.GetReward(Vector3.Distance(feet, compactor) - _bagOffset);
                    if (reward <= 0) continue;
                    tested++;
                    if (FindClearArc(feet, targets, bagLayers)) _throwReward = reward;
                }
                if (_throwReward > 0) break;
            }
            LogThrowSpot(settings, compactor, tested, timer.ElapsedMilliseconds);
            return _throwReward > 0;
        }

        // Distances that pay a bonus, from the best paid one.
        [HideFromIl2Cpp]
        private static List<float> PayingDistances(DistanceSettings settings)
        {
            var distances = new List<float>();
            for (int metres = 5; metres <= 80; metres++)
            {
                if (settings.GetReward(metres + 0.3f) <= 0) continue;
                distances.Add(metres + 0.3f);
                distances.Add(metres + 0.7f);
            }
            distances.Sort((a, b) => settings.GetReward(b).CompareTo(settings.GetReward(a)));
            return distances;
        }

        // The box containing the piles, the compactor and the garage: outside it the player could fall off the map.
        private static Bounds JunkyardArea(Vector3 compactor)
        {
            var area = new Bounds(compactor, Vector3.one * 6f);
            foreach (var zone in UnityObject.FindObjectsOfType<JunkZoneController>())
                if (zone.Collider != null) area.Encapsulate(zone.Collider.bounds);
            Vector3 garage;
            if (GaragePoint(out garage)) area.Encapsulate(garage);
            return area;
        }

        // Points to aim at, in order of preference.
        [HideFromIl2Cpp]
        private List<Vector3> ThrowTargets()
        {
            var targets = new List<Vector3>();
            targets.Add(CompactorOpening());
            if (_compactor._bagEntryPoint != null) targets.Add(_compactor._bagEntryPoint.position);
            targets.Add(CompactorOpening() + Vector3.up * 0.6f);
            return targets;
        }

        // Centre of the area that takes the bags.
        private Vector3 CompactorOpening()
        {
            Collider area = _compactor._bagCollisionCollider;
            return area != null ? area.bounds.center : _compactor.transform.position + Vector3.up;
        }

        // The player must fit, at about the compactor's height, with free space around the bag too.
        private bool IsRoomToThrow(Vector3 feet, float compactorHeight, int bagLayers)
        {
            if (Mathf.Abs(feet.y - compactorHeight) > 2.5f) return false;
            if (Physics.CheckSphere(feet + Vector3.up * 1f, 0.35f, ObstacleLayers(), QueryTriggerInteraction.Ignore)) return false;
            // IsArcClear can't see what the bag already touches at the start.
            return !Physics.CheckSphere(feet + Vector3.up * HandHeight, 0.8f, bagLayers, QueryTriggerInteraction.Ignore);
        }

        // Looks for a target and an angle with a clear path from this spot, and remembers them.
        [HideFromIl2Cpp]
        private bool FindClearArc(Vector3 feet, List<Vector3> targets, int bagLayers)
        {
            Vector3 hand = feet + Vector3.up * HandHeight;
            foreach (Vector3 target in targets)
                foreach (float angle in ThrowAngles)
                {
                    if (HasFailed(feet, angle) || !IsArcClear(hand, target, angle, bagLayers)) continue;
                    _throwFeet = feet;
                    _throwAngle = angle;
                    _throwTarget = target;
                    return true;
                }
            return false;
        }

        // Starting velocity needed to hit the target at the given angle, and the flight time. False if impossible.
        // From the equations of projectile motion: speed² = g·d² / (2·cos²(angle)·(d·tan(angle) - rise)).
        private static bool Ballistic(Vector3 from, Vector3 to, float degrees, out Vector3 velocity, out float time)
        {
            velocity = Vector3.zero;
            time = 0f;
            Vector3 flat = to - from;
            float rise = flat.y, gravity = -Physics.gravity.y;
            flat.y = 0f;
            float distance = flat.magnitude, angle = degrees * Mathf.Deg2Rad, cos = Mathf.Cos(angle);
            float divisor = 2f * cos * cos * (distance * Mathf.Tan(angle) - rise);
            if (distance < 0.5f || divisor <= 0.01f || gravity <= 0f) return false;
            float speed = Mathf.Sqrt(gravity * distance * distance / divisor);
            velocity = flat / distance * (speed * cos) + Vector3.up * (speed * Mathf.Sin(angle));
            time = distance / (speed * cos);
            return true;
        }

        // Follows the arc in 14 straight pieces, checking that a bag-sized ball passes through each one.
        private bool IsArcClear(Vector3 from, Vector3 to, float degrees, int layers)
        {
            Vector3 velocity;
            float time;
            if (!Ballistic(from, to, degrees, out velocity, out time)) return false;
            const int pieces = 14;
            Vector3 last = from;
            for (int i = 1; i <= pieces; i++)
            {
                float t = time * i / pieces;
                Vector3 next = from + velocity * t + Physics.gravity * (0.5f * t * t);
                Vector3 piece = next - last;
                RaycastHit hit;
                if (Physics.SphereCast(last, 0.35f, piece.normalized, out hit, piece.magnitude, layers, QueryTriggerInteraction.Ignore))
                {
                    // Touching something right at the target means that the bag has arrived.
                    // On the compactor only the opening counts: a bag landing on its roof stays there.
                    bool isCompactor = hit.collider != null && hit.collider.GetComponentInParent<TrashCan>() != null;
                    if (Vector3.Distance(hit.point, to) < (isCompactor ? 1.2f : 0.8f)) return true;
                    if (hit.collider != null) CountBlocker(hit.collider, i <= 3 ? " (start)" : i >= pieces - 3 ? " (arrival)" : " (flight)");
                    return false;
                }
                last = next;
            }
            return true;
        }

        // The layers that a thrown bag collides with, one bit per layer.
        private int BagLayers()
        {
            var bagData = _player._junkBagData;
            if (bagData == null || bagData.Prefab == null) return ObstacleLayers();
            // Starts from what stops the player and from the trash, or a pile in the way would go unnoticed.
            int layers = ObstacleLayers() | _raycast._junkLayerMask.value | _player._pickupLayerMask.value;
            // Then adds what the bag collides with, both in hand and in flight, where its layer is different.
            int inHand = bagData.Prefab.gameObject.layer;
            for (int i = 0; i < 32; i++)
                if (!Physics.GetIgnoreLayerCollision(inHand, i) || (_bagLayer >= 0 && !Physics.GetIgnoreLayerCollision(_bagLayer, i))) layers |= 1 << i;
            int player = _motor.gameObject.layer;
            return layers & ~(1 << player);
        }

        // ---------- Failed throws ----------

        // Called when the piles change: earlier misses no longer apply.
        private void ForgetFailedThrows()
        {
            _throwingOff = false;
            _misses = 0;
            _failedThrows.Clear();
        }

        private bool HasFailed(Vector3 feet, float angle)
        {
            foreach (var failed in _failedThrows)
                if (Mathf.Abs(failed.Angle - angle) < 1f && Vector3.Distance(failed.Feet, feet) < 2.5f) return true;
            return false;
        }

        private void ThrowFailed(string why)
        {
            _misses++;
            // Only this arc is ruled out, for 5 minutes: another one from the same spot may work.
            _failedThrows.Add(new FailedThrow { Until = Time.unscaledTime + 300f, Feet = _throwFeet, Angle = _throwAngle });
            if (_misses >= 5) StopThrowing(Time.unscaledTime);
            Plugin.Logger.LogWarning("Throw failed: " + why + (_throwingOff ? ". Back to handing bags in" : ""));
        }

        // Bags are handed in for the next 10 minutes.
        private void StopThrowing(float now)
        {
            _throwingOff = true;
            _retryThrowing = now + 600f;
        }

        // ---------- Throwing ----------

        // Goes to the best spot. False if the bag can't be thrown.
        private bool StartThrow(float now)
        {
            var bag = _player._activeBag;
            if (bag == null || !bag.IsAtLeastHalfFull) return false;
            _failedThrows.RemoveAll(failed => now >= failed.Until);
            // Recalculated for every bag: piles change and may clear a better spot.
            if (!FindThrowSpot()) return false;
            Teleport(_throwFeet);
            TurnView(_throwTarget - (_throwFeet + Vector3.up * EyeHeight), 0f);
            _status = "throwing the bag";
            _throwStep = ThrowStep.Release;
            _wait = now + 0.6f;
            return true;
        }

        private void ThrowTick(float now)
        {
            _status = "throwing the bag";
            if (_throwStep == ThrowStep.Release) { ReleaseBag(now); return; }

            // The compactor hides the bag once it has taken it.
            bool taken = _thrownBag == null || !_thrownBag.gameObject.activeInHierarchy || !_thrownBag.HasPlayerThrowStartPosition;
            if (_throwStep == ThrowStep.Launch) { LaunchBag(now, taken); return; }
            if (taken) { BagArrived(now); return; }
            if (_throwStep == ThrowStep.Flying) SteerBag(now);
            if (now < _throwDeadline) return;

            if (_throwStep == ThrowStep.Flying) BagMissed(now);
            else TakeBagBack(now);
        }

        // Lets the bag go and works out the bonus from the distance measured by the game.
        private void ReleaseBag(float now)
        {
            _thrownBag = _player._activeBag;
            if (_thrownBag == null) { _throwStep = ThrowStep.None; return; }
            IntPtr bag = _thrownBag.Pointer;
            _player.DropByPlayer(0.3f, true);      // with zero force the game treats it as "put down" and refuses
            Pickup held = _player._pickup;
            if (held != null && held.Pointer == bag)
            {
                _throwStep = ThrowStep.None;
                ThrowFailed("the game won't release the bag from here");
                return;
            }

            if (!_thrownBag.HasPlayerThrowStartPosition) _thrownBag.MarkPlayerThrowStartPosition(_player.transform.position);
            float measured = Vector3.Distance(_thrownBag.PlayerThrowStartPosition, _compactor.transform.position);
            _throwReward = _config.DistanceSettings.GetReward(measured);
            // If the game measures from another point than expected, choose the next spots accordingly.
            float offset = Vector3.Distance(_throwFeet, _compactor.transform.position) - measured;
            if (Mathf.Abs(offset - _bagOffset) > 0.15f && Mathf.Abs(offset) < 3f)
            {
                Plugin.Logger.LogInfo("Distance measured by the game " + measured.ToString("0.00") + "m: offset " + _bagOffset.ToString("0.00")
                    + " -> " + offset.ToString("0.00") + ", recalculating the spot");
                _bagOffset = offset;
            }
            _throwStep = ThrowStep.Launch;
            _throwDeadline = now + 1f;
            _wait = now + 0.04f;
        }

        // Gives the bag the speed that takes it to the target.
        private void LaunchBag(float now, bool taken)
        {
            Rigidbody body = taken ? null : _thrownBag.Rigidbody;
            Vector3 velocity;
            float time;
            if (body == null || !Ballistic(_thrownBag.transform.position, _throwTarget, _throwAngle, out velocity, out time))
            {
                // Not ready yet: try again for a second, then move on to recovering the bag.
                if (now < _throwDeadline && !taken) return;
                _throwStep = ThrowStep.Assisted;
                _throwDeadline = now;
                return;
            }
            body.isKinematic = false;
            body.useGravity = true;
            body.linearDamping = 0f;
            body.linearVelocity = velocity;
            _throwArrival = now + time;
            _throwSpeed = velocity.magnitude;
            _nextTrail = now;
            _closest = float.MaxValue;
            _trail = " start " + _thrownBag.transform.position.ToString() + " velocity " + velocity.ToString() + " time " + time.ToString("0.0") + "s |";
            _bags++;
            _throwStep = ThrowStep.Flying;
            _throwDeadline = now + time + 2f;
        }

        // Keeps the bag on the arc that reaches the target at the expected time.
        private void SteerBag(float now)
        {
            Vector3 position = _thrownBag.transform.position;
            Rigidbody body = _thrownBag.Rigidbody;
            _closest = Mathf.Min(_closest, Vector3.Distance(position, _throwTarget));
            if (now >= _nextTrail)
            {
                _nextTrail = now + 0.3f;
                _bagLayer = _thrownBag.gameObject.layer;
                _trail += " " + position.ToString() + (body != null ? "@" + body.linearVelocity.magnitude.ToString("0") : "");
            }
            float timeLeft = _throwArrival - now;
            if (body == null || timeLeft <= 0.12f) return;
            Vector3 velocity = (_throwTarget - position) / timeLeft - Physics.gravity * (0.5f * timeLeft);
            body.linearVelocity = Vector3.ClampMagnitude(velocity, _throwSpeed * 1.4f);
        }

        private void BagArrived(float now)
        {
            bool assisted = _throwStep == ThrowStep.Assisted;
            if (!assisted) _misses = 0;
            _throwBonus += _throwReward;
            Plugin.Logger.LogInfo("Bag thrown #" + _bags + ", bonus " + _throwReward + (assisted ? " (assisted)" : ""));
            _thrownBag = null;
            _throwStep = ThrowStep.None;
            _wait = now + 0.3f;
        }

        // Drops the bag into the compactor from above, so it isn't lost.
        private void BagMissed(float now)
        {
            ThrowFailed("bag stopped " + Vector3.Distance(_thrownBag.transform.position, CompactorOpening()).ToString("0.0") + "m from the target, layer " + _bagLayer
                + ", angle " + _throwAngle + ", closest " + _closest.ToString("0.0") + "m;" + _trail);
            Rigidbody body = _thrownBag.Rigidbody;
            _thrownBag.transform.position = CompactorOpening() + Vector3.up * 1.5f;
            if (body != null) { body.isKinematic = false; body.linearVelocity = Vector3.down * 3f; }
            _throwStep = ThrowStep.Assisted;
            _throwDeadline = now + 3f;
        }

        // Last resort: picks the bag up again, to hand it in normally.
        private void TakeBagBack(float now)
        {
            StopThrowing(now);
            _throwStep = ThrowStep.None;
            _wait = now + 1.5f;
            BagPickup bag = _thrownBag;
            _thrownBag = null;
            if (bag == null || !bag.gameObject.activeInHierarchy) return;
            Pickup held = _player._pickup;
            if (held != null && held.Pointer == bag.Pointer) return;
            Plugin.Logger.LogWarning("Picking the bag up again to hand it in");
            Vector3 position = bag.transform.position;
            Teleport(GroundAt(position, position.y));
            _player.Pick(bag, false);
        }

        // ---------- Log ----------

        private void CountBlocker(Collider collider, string where)
        {
            string name = collider.name + "/" + LayerMask.LayerToName(collider.gameObject.layer) + where;
            int count;
            _blockers.TryGetValue(name, out count);
            _blockers[name] = count + 1;
        }

        // Explains the choice in the log, only when it changes.
        private void LogThrowSpot(DistanceSettings settings, Vector3 compactor, int tested, long milliseconds)
        {
            string spot = _throwReward + "@" + _throwFeet.ToString() + "/" + _throwAngle;
            if (spot == _loggedSpot) return;
            _loggedSpot = spot;

            string ranges = "";
            var rewards = settings._rewardRanges;
            for (int i = 0; rewards != null && i < rewards.Length; i++)
                if (rewards[i] != null) ranges += " [" + rewards[i]._minDistance + "-" + rewards[i]._maxDistance + "m: " + rewards[i]._baseReward + " +" + rewards[i]._rewardPerAdditionalMeter + "/m]";
            string chosen = _throwReward <= 0 ? "none"
                : _throwFeet.ToString() + " " + Vector3.Distance(_throwFeet, compactor).ToString("0.0") + "m, bonus " + _throwReward + ", angle " + _throwAngle;
            Plugin.Logger.LogInfo("Throw: ranges" + ranges + " | spots tested " + tested + " in " + milliseconds + " ms | chosen " + chosen);

            var worst = new List<KeyValuePair<string, int>>(_blockers);
            worst.Sort((a, b) => b.Value.CompareTo(a.Value));
            string obstacles = "";
            for (int i = 0; i < worst.Count && i < 8; i++) obstacles += " [" + worst[i].Key + " x" + worst[i].Value + "]";
            Collider area = _compactor._bagCollisionCollider;
            Transform entry = _compactor._bagEntryPoint;
            Plugin.Logger.LogInfo("Obstacles:" + obstacles + " | compactor " + compactor.ToString() + " target " + CompactorOpening().ToString()
                + (area != null ? " size " + area.bounds.size.ToString() : "") + " entry " + (entry != null ? entry.position.ToString() : "-"));
        }
    }
}
