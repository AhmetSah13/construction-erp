import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { ApiError } from '../api/http';
import Button from '../ui/Button';
import { Card, CardBody, CardFooter, CardHeader } from '../ui/Card';
import { Checkbox, Input, Select, Textarea } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  createParty,
  getParty,
  PARTY_KINDS,
  PARTY_ROLES,
  updateParty,
  type PartyKind,
  type PartyRole,
  type PartyWriteRequest,
} from './partiesApi';
import { PARTY_KIND_LABELS, PARTY_ROLE_LABELS } from './partyLabels';

interface PartyFormValues {
  displayName: string;
  kind: PartyKind;
  roles: PartyRole[];
  taxNumber: string;
  taxOffice: string;
  email: string;
  phone: string;
  address: string;
}

const EMPTY_FORM: PartyFormValues = {
  displayName: '',
  kind: 'Organization',
  roles: [],
  taxNumber: '',
  taxOffice: '',
  email: '',
  phone: '',
  address: '',
};

function orNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

function toRequest(values: PartyFormValues): PartyWriteRequest {
  return {
    displayName: values.displayName.trim(),
    kind: values.kind,
    roles: values.roles,
    taxNumber: orNull(values.taxNumber),
    taxOffice: orNull(values.taxOffice),
    email: orNull(values.email),
    phone: orNull(values.phone),
    address: orNull(values.address),
  };
}

export default function PartyFormPage() {
  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['party', id],
    queryFn: () => getParty(id!),
    enabled: isEdit,
  });

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<PartyFormValues>({ defaultValues: EMPTY_FORM });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    reset({
      displayName: existing.data.displayName,
      kind: existing.data.kind,
      roles: [...existing.data.roles],
      taxNumber: existing.data.taxNumber ?? '',
      taxOffice: existing.data.taxOffice ?? '',
      email: existing.data.email ?? '',
      phone: existing.data.phone ?? '',
      address: existing.data.address ?? '',
    });
  }, [existing.data, reset]);

  const save = useMutation({
    mutationFn: (values: PartyFormValues) =>
      isEdit ? updateParty(id, toRequest(values)) : createParty(toRequest(values)),
    onSuccess: async (party) => {
      await queryClient.invalidateQueries({ queryKey: ['parties'] });
      await queryClient.invalidateQueries({ queryKey: ['party', party.id] });

      navigate(`/parties/${party.id}`);
    },
    onError: (error: unknown) => {
      setFormError(
        error instanceof ApiError && error.validationErrors !== null
          ? Object.values(error.validationErrors).flat().join(' ')
          : toMessage(error),
      );
    },
  });

  const busy = isSubmitting || save.isPending;

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Cari yükleniyor…" rows={5} />;
  }

  if (isEdit && existing.isError) {
    return (
      <Alert tone="danger" title="Cari yüklenemedi">
        {toMessage(existing.error)}
      </Alert>
    );
  }

  if (isEdit && existing.data?.isArchived === true) {
    return (
      <Alert tone="danger" title="Düzenleme kapalı">
        Bu cari arşivlendiği için artık düzenlenemez.
      </Alert>
    );
  }

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Cariyi Düzenle' : 'Yeni Cari'}
        description={
          isEdit
            ? 'Cari bilgilerini güncelleyin. Kaydetmeden çıkmak için İptal’e basın.'
            : 'Müşteri, tedarikçi veya taşeron kaydı oluşturun.'
        }
      />

      <form
        noValidate
        onSubmit={(event) => {
          setFormError(null);
          void handleSubmit((values) => save.mutateAsync(values).catch(() => undefined))(event);
        }}
      >
        {formError !== null && (
          <Alert tone="danger" className="mb-4" title="Kayıt başarısız">
            {formError}
          </Alert>
        )}

        <Card className="mb-4">
          <CardHeader title="Temel Bilgiler" description="Zorunlu alanlar * ile işaretlenmiştir." />
          <CardBody className="grid gap-4 md:grid-cols-2">
            <Input
              label="Cari Adı / Unvanı *"
              className="md:col-span-2"
              {...register('displayName', {
                required: 'Cari adı / unvanı zorunludur.',
                maxLength: {
                  value: 200,
                  message: 'Cari adı / unvanı en fazla 200 karakter olabilir.',
                },
              })}
              error={errors.displayName?.message}
            />

            <Select label="Cari Türü *" {...register('kind')}>
              {PARTY_KINDS.map((kind) => (
                <option key={kind} value={kind}>
                  {PARTY_KIND_LABELS[kind]}
                </option>
              ))}
            </Select>

            <div className="md:col-span-2">
              <fieldset>
                <legend className="mb-2 text-xs font-medium text-neutral-700">
                  Cari Rolleri *
                </legend>
                <p className="mb-3 text-xs text-neutral-500">
                  En az bir rol seçin. Aynı cari birden fazla rolde olabilir.
                </p>
                <div className="flex flex-col gap-2 sm:flex-row sm:flex-wrap">
                  {PARTY_ROLES.map((role) => (
                    <Checkbox
                      key={role}
                      label={PARTY_ROLE_LABELS[role]}
                      value={role}
                      {...register('roles', { required: 'En az bir cari rolü seçin.' })}
                    />
                  ))}
                </div>
                {errors.roles && (
                  <p className="mt-2 text-xs font-medium text-danger-700" role="alert">
                    {errors.roles.message}
                  </p>
                )}
              </fieldset>
            </div>
          </CardBody>
        </Card>

        <Card className="mb-4">
          <CardHeader title="Vergi ve Kimlik Bilgileri" />
          <CardBody className="grid gap-4 md:grid-cols-2">
            <Input
              label="Vergi / T.C. Kimlik Numarası"
              {...register('taxNumber', { maxLength: 20 })}
            />
            <Input label="Vergi Dairesi" {...register('taxOffice', { maxLength: 100 })} />
          </CardBody>
        </Card>

        <Card className="mb-4">
          <CardHeader title="İletişim Bilgileri" />
          <CardBody className="grid gap-4 md:grid-cols-2">
            <Input label="Telefon" {...register('phone', { maxLength: 50 })} />
            <Input
              label="E-posta"
              type="email"
              {...register('email', {
                pattern: {
                  value: /^\S+@\S+\.\S+$/,
                  message: 'Geçerli bir e-posta adresi girin.',
                },
              })}
              error={errors.email?.message}
            />
            <Textarea
              label="Adres"
              className="md:col-span-2"
              rows={3}
              {...register('address', { maxLength: 1000 })}
            />
          </CardBody>

          <CardFooter className="flex flex-wrap items-center justify-end gap-2">
            <Button
              type="button"
              variant="outline"
              onClick={() => navigate('/parties')}
              disabled={busy}
            >
              İptal
            </Button>
            <Button type="submit" variant="primary" disabled={busy}>
              {busy ? 'Kaydediliyor…' : 'Kaydet'}
            </Button>
          </CardFooter>
        </Card>
      </form>
    </section>
  );
}
