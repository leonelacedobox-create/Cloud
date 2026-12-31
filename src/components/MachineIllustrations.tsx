import type { ReactNode } from 'react';
import {
  Beam,
  Blueprint,
  Body,
  Cable,
  Disc,
  Grip,
  Lever,
  Motion,
  Muscle,
  Pad,
  Pivot,
  Pulley,
  Roller,
  Stack,
} from './illustrations/primitives';

/**
 * Código visual: gris = estructura, oscuro = almohadillas, cian = agarres,
 * poleas y carga, verde = dirección del movimiento, rojo = músculo que trabaja.
 */
const ILLUSTRATIONS: Record<string, ReactNode> = {
  'press-pecho': (
    <>
      <Stack x={34} />
      <Beam d="M64 30H140M92 30V160M80 160H172M112 124V160" />
      <Pad d="M108 64L102 112" />
      <Pad d="M106 120H138" />
      <Body head={[122, 50]} torso="M120 72L116 108" limbs={['M118 110H148L152 156', 'M120 72L134 92L156 82']} />
      <Muscle d="M125 72L124 86" />
      <Lever d="M140 30L158 82" />
      <Pivot at={[140, 30]} />
      <Grip d="M158 72V92" />
      <Motion from={[172, 82]} to={[210, 82]} />
    </>
  ),
  'peck-deck': (
    <>
      <Beam d="M120 26V160M88 160H152M62 26H178" />
      <Pad d="M120 58V104" width={30} />
      <Pad d="M100 124H140" />
      <Body
        head={[120, 44]}
        torso="M112 68H128L124 112H116Z"
        limbs={['M106 68L72 78V52', 'M134 68L168 78V52', 'M114 118L98 126V156', 'M126 118L142 126V156']}
      />
      <Muscle d="M111 76H116M124 76H129" width={11} />
      <Lever d="M62 26V80M178 26V80" />
      <Pad d="M62 48V80M178 48V80" width={12} />
      <Pivot at={[62, 26]} />
      <Pivot at={[178, 26]} />
      <Motion from={[44, 92]} via={[62, 118]} to={[90, 108]} />
      <Motion from={[196, 92]} via={[178, 118]} to={[150, 108]} />
    </>
  ),
  'cruce-poleas': (
    <>
      <Stack x={16} top={20} width={28} />
      <Stack x={196} top={20} width={28} />
      <Beam d="M44 20H196" />
      <Body
        head={[120, 48]}
        torso="M113 70H127L124 104H116Z"
        limbs={['M108 70L88 84L96 104', 'M132 70L152 84L144 104', 'M116 108L108 156', 'M124 108L132 156']}
      />
      <Muscle d="M112 78H116M124 78H128" width={11} />
      <Cable d="M54 38L96 104M186 38L144 104" />
      <Pulley at={[54, 36]} />
      <Pulley at={[186, 36]} />
      <Grip d="M91 107L101 101M149 107L139 101" />
      <Motion from={[78, 104]} via={[88, 126]} to={[110, 124]} />
      <Motion from={[162, 104]} via={[152, 126]} to={[130, 124]} />
    </>
  ),
  'jalon-pecho': (
    <>
      <Stack x={24} top={16} />
      <Beam d="M54 18H136M136 128V160M112 160H160" />
      <Pad d="M116 126H156" />
      <Body
        head={[136, 62]}
        torso="M128 84H144L140 116H132Z"
        limbs={['M123 84L104 72L98 48', 'M149 84L168 72L174 48', 'M130 120L114 126V156', 'M142 120L158 126V156']}
      />
      <Muscle d="M127 90L131 106M145 90L141 106" />
      <Pad d="M102 116H126M146 116H170" width={11} />
      <Cable d="M136 22V42" />
      <Pulley at={[136, 20]} />
      <Lever d="M80 54L94 44H178L192 54" />
      <Grip d="M80 54L94 45M192 54L178 45" />
      <Motion from={[206, 52]} to={[206, 92]} />
    </>
  ),
  'remo-maquina': (
    <>
      <Stack x={184} />
      <Beam d="M184 150H70M88 128V150M128 112V150M70 150V160M160 150V160" />
      <Pad d="M72 124H102" />
      <Pad d="M126 74V108" />
      <Body head={[106, 48]} torso="M106 72L94 112" limbs={['M94 114L122 122L138 146', 'M106 72L128 90L156 80']} />
      <Muscle d="M99 74L93 94" />
      <Lever d="M166 146L158 78" />
      <Pivot at={[166, 146]} />
      <Grip d="M157 70L160 90" />
      <Motion from={[166, 54]} to={[128, 54]} />
    </>
  ),
  'remo-polea-baja': (
    <>
      <Stack x={192} />
      <Beam d="M34 132H192M44 132V160M150 132V160" />
      <Pad d="M36 122H100" />
      <Beam d="M154 132L166 102" />
      <Body head={[78, 50]} torso="M76 74L70 110" limbs={['M72 112L112 98L152 118', 'M76 74L94 94L118 86']} />
      <Muscle d="M70 76L66 96" />
      <Cable d="M122 86L182 80" />
      <Pulley at={[182, 80]} />
      <Grip d="M120 78V94" />
      <Motion from={[158, 62]} to={[114, 62]} />
    </>
  ),
  'prensa-piernas': (
    <>
      <Beam d="M88 156L200 44M200 44V160M36 160H206M52 132V160" />
      <Pad d="M36 98L68 136" width={12} />
      <Pad d="M72 142L92 146" width={12} />
      <Body head={[46, 84]} torso="M56 98L78 126" limbs={['M80 128L98 86L132 92', 'M58 102L78 112L88 130']} />
      <Muscle d="M83 119L96 90" />
      <Lever d="M136 92L172 56" width={9} />
      <Lever d="M118 74L154 110" width={8} />
      <Disc at={[168, 76]} r={18} />
      <Grip d="M84 132L94 126" />
      <Motion from={[132, 58]} to={[160, 30]} />
    </>
  ),
  'extension-cuadriceps': (
    <>
      <Stack x={30} />
      <Beam d="M60 150H134M90 112V150M126 112V150M76 150V160M134 150V160" />
      <Pad d="M84 56L90 102" />
      <Pad d="M94 110H128" />
      <Body head={[104, 44]} torso="M100 66L104 98" limbs={['M104 100H136L156 132', 'M100 68L108 88L104 104']} />
      <Muscle d="M112 98H132" />
      <Lever d="M134 110L150 138" />
      <Pivot at={[134, 110]} />
      <Roller at={[164, 134]} r={8} />
      <Lever d="M150 138L160 135" />
      <Motion from={[184, 142]} via={[206, 116]} to={[194, 86]} />
    </>
  ),
  'curl-femoral': (
    <>
      <Stack x={24} top={44} />
      <Beam d="M54 146H176M84 112V146M140 112V146M70 146V160M176 146V160" />
      <Pad d="M72 108L112 100L152 108" />
      <Body head={[66, 82]} torso="M82 90L112 88" limbs={['M114 88L158 96L182 74', 'M82 92L74 108L80 126']} />
      <Muscle d="M124 87L150 92" />
      <Lever d="M160 110L190 84" />
      <Pivot at={[160, 110]} />
      <Roller at={[188, 68]} r={8} />
      <Lever d="M190 84L188 74" />
      <Grip d="M74 128H88" />
      <Motion from={[208, 92]} via={[210, 48]} to={[172, 38]} />
    </>
  ),
  'sentadilla-hack': (
    <>
      <Beam d="M62 28L138 160M40 160H200M62 28V160" />
      <Beam d="M150 156L186 136" width={8} />
      <Pad d="M84 54L114 106" width={12} />
      <Body head={[98, 44]} torso="M106 64L124 98" limbs={['M126 100L160 96L166 140', 'M106 66L122 80L112 58']} />
      <Muscle d="M133 98L156 95" />
      <Pad d="M94 62L108 54" width={9} />
      <Disc at={[82, 92]} r={17} />
      <Grip d="M112 60L120 55" />
      <Motion from={[172, 78]} to={[146, 34]} />
    </>
  ),
  'elevacion-gemelos': (
    <>
      <Stack x={40} top={20} />
      <Beam d="M70 24H92M92 24V160M80 160H164" />
      <Beam d="M126 154H156" width={12} />
      <Body head={[134, 38]} torso="M130 62L130 94" limbs={['M130 96L132 120L130 142L140 145', 'M132 64L146 74L140 54']} />
      <Muscle d="M129 124L128 136" />
      <Lever d="M92 62L136 50" />
      <Pivot at={[92, 62]} />
      <Pad d="M120 51H140" width={9} />
      <Grip d="M144 48V60" />
      <Motion from={[176, 128]} to={[176, 84]} />
    </>
  ),
  'press-hombros': (
    <>
      <Stack x={34} />
      <Beam d="M64 150H160M92 40V150M118 124V150M76 150V160M156 150V160" />
      <Pad d="M108 64L106 112" />
      <Pad d="M110 120H142" />
      <Body head={[126, 52]} torso="M122 76L120 108" limbs={['M122 110H150L154 156', 'M122 76L142 88L148 62']} />
      <Muscle d="M122 75L128 79" width={10} />
      <Lever d="M92 44L148 60" />
      <Pivot at={[92, 44]} />
      <Grip d="M140 58L158 62" />
      <Motion from={[178, 74]} to={[178, 32]} />
    </>
  ),
  'elevaciones-laterales': (
    <>
      <Beam d="M120 30V160M86 160H154M80 60H160" />
      <Pad d="M120 62V106" width={28} />
      <Pad d="M100 126H140" />
      <Body
        head={[120, 44]}
        torso="M112 68H128L124 114H116Z"
        limbs={['M106 68L82 92L96 110', 'M134 68L158 92L144 110', 'M114 120L98 128V156', 'M126 120L142 128V156']}
      />
      <Muscle d="M105 68L100 73M135 68L140 73" width={10} />
      <Lever d="M80 60L70 96M160 60L170 96" />
      <Pivot at={[80, 60]} />
      <Pivot at={[160, 60]} />
      <Pad d="M84 78L70 94M156 78L170 94" width={11} />
      <Grip d="M91 111H101M139 111H149" />
      <Motion from={[52, 100]} via={[34, 80]} to={[40, 54]} />
      <Motion from={[188, 100]} via={[206, 80]} to={[200, 54]} />
    </>
  ),
  'banco-biceps': (
    <>
      <Beam d="M62 160H160M80 126V160M132 108V160" />
      <Pad d="M64 122H98" />
      <Body head={[100, 50]} torso="M96 74L84 110" limbs={['M86 112L112 122L108 156', 'M98 76L128 98L152 74']} />
      <Muscle d="M106 82L122 93" />
      <Pad d="M110 94L144 118" width={11} />
      <Disc at={[156, 70]} r={17} />
      <Grip d="M150 70H162" />
      <Motion from={[190, 94]} via={[198, 46]} to={[158, 34]} />
    </>
  ),
  'curl-polea': (
    <>
      <Stack x={184} top={20} />
      <Beam d="M170 24V160M170 24H184M150 160H184" />
      <Body head={[92, 38]} torso="M88 62L88 96" limbs={['M88 98L92 128L86 156', 'M90 64L92 90L118 84']} />
      <Muscle d="M93 68L94 84" />
      <Cable d="M122 84L164 148" />
      <Pulley at={[164, 148]} />
      <Grip d="M116 80L128 88" />
      <Motion from={[146, 88]} via={[146, 54]} to={[114, 48]} />
    </>
  ),
  'polea-triceps': (
    <>
      <Stack x={176} top={16} />
      <Beam d="M176 18H130M162 18V160M148 160H176" />
      <Body head={[92, 40]} torso="M88 64L84 98" limbs={['M84 100L90 128L82 156', 'M90 66L90 92L120 88']} />
      <Muscle d="M86 72L87 88" />
      <Cable d="M126 24V84" />
      <Pulley at={[130, 22]} />
      <Grip d="M114 92L126 86L138 92" />
      <Motion from={[126, 104]} to={[126, 142]} />
    </>
  ),
  'fondos-asistidos': (
    <>
      <Stack x={36} top={20} />
      <Beam d="M66 24H84M84 24V160M72 160H170M84 88H142" />
      <Body head={[122, 42]} torso="M116 66L118 100" limbs={['M118 102L122 132L98 134', 'M116 68L100 78L128 88']} />
      <Muscle d="M112 71L103 76" />
      <Lever d="M84 144H140" />
      <Pivot at={[84, 144]} />
      <Pad d="M96 142H138" />
      <Grip d="M116 88H146" />
      <Motion from={[172, 116]} to={[172, 68]} />
    </>
  ),
  'crunch-maquina': (
    <>
      <Stack x={30} />
      <Beam d="M60 150H160M88 62V150M112 124V150M76 150V160M160 150V160" />
      <Pad d="M100 84L104 112" />
      <Pad d="M106 120H138" />
      <Body head={[132, 54]} torso="M122 74Q114 92 118 108" limbs={['M118 110H150L154 146', 'M124 76L142 86L142 64']} />
      <Muscle d="M127 82Q123 92 126 102" />
      <Lever d="M88 66L108 46L138 58" />
      <Pivot at={[88, 66]} />
      <Pad d="M108 58L112 72" />
      <Grip d="M138 56L146 66" />
      <Roller at={[164, 142]} />
      <Motion from={[158, 40]} via={[190, 56]} to={[182, 96]} />
    </>
  ),
  'elevacion-piernas': (
    <>
      <Beam d="M78 24V160M56 160H140M78 94H130" />
      <Beam d="M78 124L56 160" />
      <Pad d="M88 48V90" />
      <Body head={[106, 36]} torso="M102 58L102 100" limbs={['M104 102L136 104L166 100', 'M102 60L104 82L130 82']} />
      <Muscle d="M107 72V96" />
      <Pad d="M100 90H128" width={9} />
      <Grip d="M132 74V92" />
      <Motion from={[158, 146]} via={[196, 132]} to={[194, 92]} />
    </>
  ),
  'cinta-correr': (
    <>
      <Beam d="M44 152H188" width={12} />
      <Pad d="M54 146H172" width={4} />
      <Beam d="M178 150L190 66" />
      <Lever d="M190 74H158" />
      <Pad d="M182 56L196 66" width={11} />
      <Grip d="M156 74H168" />
      <Body
        head={[122, 32]}
        torso="M116 54L108 86"
        limbs={['M108 88L134 102L126 130L136 134', 'M108 88L98 116L72 112', 'M116 56L98 70L112 84', 'M116 56L126 76L144 66']}
      />
      <Muscle d="M114 91L130 100" />
      <Motion from={[146, 168]} to={[90, 168]} />
    </>
  ),
  eliptica: (
    <>
      <Beam d="M40 158H200M160 158V62" />
      <Disc at={[64, 128]} r={24} />
      <Lever d="M64 112L148 142M64 144L156 128" />
      <Pad d="M94 124L116 132M100 138L122 134" width={6} />
      <Lever d="M148 142L160 92L140 52M156 128L160 92L172 58" />
      <Pivot at={[160, 92]} />
      <Pad d="M154 54L168 60" width={10} />
      <Body
        head={[112, 28]}
        torso="M108 50L104 80"
        limbs={['M104 82L122 102L108 124', 'M104 82L100 108L114 130', 'M108 52L120 70L140 56', 'M108 52L130 72L168 66']}
      />
      <Muscle d="M108 87L119 99" />
      <Grip d="M138 47L142 57M174 53L170 64" />
      <Motion from={[30, 102]} via={[54, 78]} to={[88, 92]} />
    </>
  ),
  'bicicleta-estatica': (
    <>
      <Beam d="M54 158H188M92 78L112 130M112 130L152 122L158 60M70 158L112 130M152 122L172 158" />
      <Disc at={[158, 126]} r={24} />
      <Pad d="M78 76H106" />
      <Grip d="M158 60H142" />
      <Pad d="M160 50L172 58" width={9} />
      <Body head={[122, 30]} torso="M114 48L96 70" limbs={['M96 72L126 88L122 116', 'M114 50L126 66L144 60']} />
      <Muscle d="M104 76L121 85" />
      <Lever d="M112 130L122 120M112 130L102 140" />
      <Pivot at={[112, 130]} />
      <Grip d="M116 119H130M95 141H109" width={5} />
      <Motion from={[92, 116]} via={[66, 126]} to={[78, 144]} />
    </>
  ),
  'remo-ergometro': (
    <>
      <Beam d="M30 140H170M38 140V160M168 140V160" />
      <Disc at={[186, 118]} r={26} />
      <Beam d="M190 92L176 60" width={4} />
      <Pad d="M168 54L180 64" width={9} />
      <Beam d="M146 138L158 114" />
      <Pad d="M64 128H92" />
      <Pivot at={[78, 138]} />
      <Body head={[70, 58]} torso="M70 82L78 116" limbs={['M80 118L118 104L148 126', 'M70 84L90 100L110 90']} />
      <Muscle d="M64 86L68 102" />
      <Cable d="M112 90L172 104" />
      <Grip d="M112 82V98" />
      <Motion from={[150, 74]} to={[106, 74]} />
    </>
  ),
};

/** Máquinas creadas por el usuario que todavía no tienen foto. */
const GENERIC: ReactNode = (
  <>
    <Stack x={50} top={24} />
    <Beam d="M80 28H152M124 128V160M104 160H176" />
    <Pad d="M110 74V112" />
    <Pad d="M114 122H148" />
    <Cable d="M156 34V78" />
    <Pulley at={[156, 30]} />
    <Grip d="M142 82H170" />
    <Motion from={[188, 56]} to={[188, 98]} />
  </>
);

export const hasIllustration = (machineId: string): boolean =>
  Object.hasOwn(ILLUSTRATIONS, machineId);

interface MachineIllustrationProps {
  machineId: string;
  className?: string;
}

/** Decorativa: el nombre de la máquina siempre debe aparecer como texto junto a ella. */
export function MachineIllustration({ machineId, className }: MachineIllustrationProps) {
  return (
    <svg viewBox="0 0 240 180" className={className} aria-hidden="true">
      <Blueprint>{hasIllustration(machineId) ? ILLUSTRATIONS[machineId] : GENERIC}</Blueprint>
    </svg>
  );
}
